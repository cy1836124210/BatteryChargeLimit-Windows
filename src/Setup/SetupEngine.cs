using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using BatteryChargeLimit.Core;

namespace BatteryChargeLimit.Setup
{
    /// <summary>
    /// Self-contained installer engine: payload is embedded in the Setup exe, so no
    /// PowerShell script, archive or network access is needed on the target machine.
    /// </summary>
    internal static class SetupEngine
    {
        public const string SetupExeName = "BatteryChargeLimit.Setup.exe";
        private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit";
        private const string PayloadApp = "Payload.BatteryChargeLimit.exe";
        private const string PayloadCli = "Payload.bcl.exe";
        private const string PayloadLicense = "Payload.LICENSE";
        private const string PayloadDisclaimer = "Payload.DISCLAIMER.md";
        private static bool _logDisabled = false;

        public static string SetupLogPath
        {
            get { return Path.Combine(Paths.DataDir, "setup.log"); }
        }

        public static void Log(string level, string message)
        {
            if (_logDisabled) return;
            try { GuardLog.WriteTo(SetupLogPath, level, message); } catch { }
        }

        private static void Report(Action<int, string> progress, int percent, string text)
        {
            Log("STEP", percent + "% " + text);
            if (progress == null) return;
            try { progress(percent, text); } catch { }
        }

        // ------------------------------------------------------------------ detection

        public static bool IsInstalled()
        {
            try
            {
                if (File.Exists(Paths.InstallExe)) return true;
                bool running;
                if (BatteryChargeLimit.Core.ServiceInstaller.IsInstalled(out running)) return true;
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallRegistryPath))
                {
                    if (key != null) return true;
                }
            }
            catch { }
            return false;
        }

        public static string GetInstalledVersion()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallRegistryPath))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("DisplayVersion");
                        if (v != null && !string.IsNullOrEmpty(v.ToString())) return v.ToString();
                    }
                }
            }
            catch { }
            try
            {
                if (File.Exists(Paths.InstallExe))
                {
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(Paths.InstallExe);
                    if (!string.IsNullOrEmpty(info.ProductVersion)) return info.ProductVersion;
                    if (!string.IsNullOrEmpty(info.FileVersion)) return info.FileVersion;
                }
            }
            catch { }
            return "";
        }

        public static bool IsServiceInstalled()
        {
            bool running;
            return BatteryChargeLimit.Core.ServiceInstaller.IsInstalled(out running);
        }

        // ------------------------------------------------------------------ install

        public static bool Install(bool createDesktopShortcut, bool createStartMenuShortcut, Action<int, string> progress, out string error)
        {
            error = "";
            _logDisabled = false;
            try
            {
                Paths.EnsureDataDir();
                Log("INFO", string.Format("安装开始：Setup v{0}，来源 {1}", AppInfo.Version, Assembly.GetExecutingAssembly().Location));

                Report(progress, 5, "正在关闭正在运行的程序…");
                CloseRunningInstances();

                Report(progress, 15, "正在停止已有的守护服务…");
                string stopError;
                if (!StopExistingService(out stopError))
                {
                    error = "无法停止已有的守护服务：" + stopError;
                    Log("ERROR", error);
                    return false;
                }

                Report(progress, 30, "正在复制程序文件…");
                if (!Directory.Exists(Paths.InstallDir)) Directory.CreateDirectory(Paths.InstallDir);
                ExtractPayload(PayloadApp, Paths.InstallExe);
                ExtractPayload(PayloadCli, Paths.InstallCli);
                ExtractPayload(PayloadLicense, Path.Combine(Paths.InstallDir, "LICENSE"));
                ExtractPayload(PayloadDisclaimer, Path.Combine(Paths.InstallDir, "DISCLAIMER.md"));
                Log("INFO", "已释放内嵌程序到 " + Paths.InstallDir);

                Report(progress, 55, "正在注册并启动后台守护服务…");
                string helperError;
                if (!RunInstalledHelper("--install-service", out helperError))
                {
                    error = "无法注册或启动后台守护服务：" + helperError;
                    Log("ERROR", error);
                    return false;
                }

                Report(progress, 75, "正在创建桌面和开始菜单快捷方式…");
                string shortcutError;
                if (!CreateShortcuts(createDesktopShortcut, createStartMenuShortcut, out shortcutError))
                {
                    error = "无法创建快捷方式：" + shortcutError;
                    Log("ERROR", error);
                    return false;
                }

                Report(progress, 88, "正在写入卸载信息…");
                CopySelfToInstallDir();
                RegisterUninstallEntry();
                Log("INFO", "安装成功");
                Report(progress, 100, "安装完成");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log("ERROR", "安装异常：" + ex);
                return false;
            }
        }

        private static void CloseRunningInstances()
        {
            Process[] processes = Process.GetProcessesByName("BatteryChargeLimit");
            foreach (Process process in processes)
            {
                try
                {
                    if (process.Id == Process.GetCurrentProcess().Id) continue;
                    if (process.MainWindowHandle == IntPtr.Zero) continue; // service and background processes are handled separately
                    string path = "";
                    try { path = process.MainModule != null ? process.MainModule.FileName : ""; } catch { }
                    bool ours = path.Length > 0 && path.StartsWith(Paths.InstallDir, StringComparison.OrdinalIgnoreCase);
                    if (!ours)
                    {
                        string title = process.MainWindowTitle ?? "";
                        ours = title.IndexOf("电池充电上限", StringComparison.Ordinal) >= 0;
                    }
                    if (!ours) continue;
                    Log("INFO", "关闭正在运行的界面进程：" + path);
                    try { process.CloseMainWindow(); } catch { }
                    if (!process.WaitForExit(3000))
                    {
                        try { process.Kill(); process.WaitForExit(3000); } catch { }
                    }
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
            Thread.Sleep(250);
        }

        private static bool StopExistingService(out string error)
        {
            error = "";
            using (ServiceController sc = FindService(out error))
            {
                if (sc == null) return true;
                try
                {
                    if (sc.Status == ServiceControllerStatus.Stopped) return true;
                    if (sc.Status != ServiceControllerStatus.StopPending)
                    {
                        try { sc.Stop(); } catch (InvalidOperationException) { }
                    }
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                    Log("INFO", "已停止守护服务");
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
        }

        private static ServiceController FindService(out string error)
        {
            error = "";
            try
            {
                ServiceController[] services = ServiceController.GetServices();
                foreach (ServiceController sc in services)
                {
                    if (string.Equals(sc.ServiceName, AppInfo.ServiceName, StringComparison.OrdinalIgnoreCase))
                    {
                        return sc;
                    }
                    sc.Dispose();
                }
            }
            catch (Exception ex) { error = ex.Message; }
            return null;
        }

        private static void ExtractPayload(string resourceName, string destination)
        {
            byte[] data;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) throw new InvalidOperationException("安装包缺少内嵌资源：" + resourceName);
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    data = memory.ToArray();
                }
            }
            WriteBytesWithRetry(destination, data);
        }

        private static void WriteBytesWithRetry(string destination, byte[] data)
        {
            string directory = Path.GetDirectoryName(destination);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temp, data);
            Exception last = null;
            try
            {
                for (int attempt = 0; attempt < 25; attempt++)
                {
                    try
                    {
                        File.Copy(temp, destination, true);
                        return;
                    }
                    catch (IOException ex) { last = ex; }
                    catch (UnauthorizedAccessException ex) { last = ex; }
                    Thread.Sleep(300);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            throw last ?? new IOException("无法写入 " + destination);
        }

        private static bool RunInstalledHelper(string arguments, out string error)
        {
            error = "";
            if (!File.Exists(Paths.InstallExe))
            {
                error = "找不到已安装的主程序：" + Paths.InstallExe;
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Paths.InstallExe;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process process = Process.Start(psi))
                {
                    if (!process.WaitForExit(60000))
                    {
                        try { process.Kill(); } catch { }
                        error = "守护服务助手超时（" + arguments + "）";
                        return false;
                    }
                    if (process.ExitCode != 0)
                    {
                        error = "服务助手退出码 " + process.ExitCode + "；详情见 " + Path.Combine(Paths.DataDir, "install.log");
                        return false;
                    }
                }
                Log("INFO", "服务助手完成：" + arguments);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool CreateShortcuts(bool desktop, bool startMenu, out string error)
        {
            error = "";
            try
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                string programsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
                if (string.IsNullOrEmpty(desktopDir)) desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(programsDir)) programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if (desktop) CreateOneShortcut(desktopDir, Paths.InstallExe);
                if (startMenu) CreateOneShortcut(programsDir, Paths.InstallExe);
                Log("INFO", string.Format("快捷方式：桌面={0}，开始菜单={1}", desktop, startMenu));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void CreateOneShortcut(string directory, string target)
        {
            if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("无法定位快捷方式目录");
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            string linkPath = Path.Combine(directory, AppInfo.ProductName + ".lnk");
            if (File.Exists(linkPath))
            {
                try { File.Delete(linkPath); } catch { }
            }
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("WScript.Shell COM 组件不可用");
            object shellObject = Activator.CreateInstance(shellType);
            object shortcutObject = null;
            try
            {
                dynamic shell = shellObject;
                dynamic shortcut = shell.CreateShortcut(linkPath);
                shortcutObject = shortcut;
                shortcut.TargetPath = target;
                shortcut.WorkingDirectory = Path.GetDirectoryName(target);
                shortcut.IconLocation = target + ",0";
                shortcut.Description = "电池充电上限 — 保护电池，限制充电上限";
                shortcut.Save();
            }
            finally
            {
                try { if (shortcutObject != null) Marshal.FinalReleaseComObject(shortcutObject); } catch { }
                try { if (shellObject != null) Marshal.FinalReleaseComObject(shellObject); } catch { }
            }
            Log("INFO", "快捷方式：" + linkPath);
        }

        private static void CopySelfToInstallDir()
        {
            string source = Assembly.GetExecutingAssembly().Location;
            string target = Path.Combine(Paths.InstallDir, SetupExeName);
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
            byte[] data = File.ReadAllBytes(source);
            WriteBytesWithRetry(target, data);
            Log("INFO", "已复制卸载程序到 " + target);
        }

        private static void RegisterUninstallEntry()
        {
            long totalBytes = 0;
            foreach (string file in new string[] { Paths.InstallExe, Paths.InstallCli, Path.Combine(Paths.InstallDir, SetupExeName) })
            {
                try { if (File.Exists(file)) totalBytes += new FileInfo(file).Length; } catch { }
            }
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegistryPath))
            {
                if (key == null) throw new InvalidOperationException("无法写入卸载注册表项");
                string setupPath = Path.Combine(Paths.InstallDir, SetupExeName);
                key.SetValue("DisplayName", AppInfo.ProductName);
                key.SetValue("DisplayVersion", AppInfo.Version);
                key.SetValue("Publisher", "Battery Charge Limit");
                key.SetValue("DisplayIcon", Paths.InstallExe + ",0");
                key.SetValue("InstallLocation", Paths.InstallDir);
                key.SetValue("UninstallString", "\"" + setupPath + "\" --uninstall");
                key.SetValue("QuietUninstallString", "\"" + setupPath + "\" --uninstall --silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("EstimatedSize", (int)Math.Max(1, totalBytes / 1024), RegistryValueKind.DWord);
                key.SetValue("Comments", "小米 / 红米笔记本充电上限、固件回读与后台自动守护（Windows 版）");
            }
            Log("INFO", "已注册卸载信息");
        }

        private static void UnregisterUninstallEntry()
        {
            try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegistryPath, false); }
            catch (Exception ex) { Log("WARN", "删除卸载注册表项失败：" + ex.Message); }
        }

        // ------------------------------------------------------------------ uninstall

        public static bool Uninstall(bool removeData, Action<int, string> progress, out string error)
        {
            error = "";
            _logDisabled = false;
            var warnings = new List<string>();
            try
            {
                Log("INFO", "卸载开始：Setup v" + AppInfo.Version);
                Report(progress, 10, "正在关闭正在运行的程序…");
                CloseRunningInstances();

                Report(progress, 25, "正在停止并移除后台守护服务…");
                bool serviceRemoved = true;
                if (File.Exists(Paths.InstallExe))
                {
                    string helperError;
                    if (!RunInstalledHelper("--uninstall-service", out helperError))
                    {
                        Log("WARN", "卸载助手失败，尝试直接移除服务：" + helperError);
                        serviceRemoved = RemoveServiceDirect(out helperError);
                        if (!serviceRemoved) warnings.Add("移除后台服务失败：" + helperError);
                    }
                }
                else
                {
                    string directError;
                    serviceRemoved = RemoveServiceDirect(out directError);
                    if (!serviceRemoved) warnings.Add("移除后台服务失败：" + directError);
                }

                Report(progress, 45, "正在删除快捷方式与卸载信息…");
                DeleteShortcuts();
                UnregisterUninstallEntry();

                Report(progress, 65, "正在删除程序文件…");
                string currentExe = Assembly.GetExecutingAssembly().Location;
                bool selfInsideInstallDir = currentExe.StartsWith(Paths.InstallDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                bool filesClean = true;
                if (Directory.Exists(Paths.InstallDir))
                {
                    if (selfInsideInstallDir)
                    {
                        DeleteInstallDirExceptSelf(currentExe);
                        ScheduleSelfCleanup(Paths.InstallDir, currentExe);
                        Log("INFO", "已安排退出后清理安装目录：" + Paths.InstallDir);
                    }
                    else
                    {
                        filesClean = DeleteDirectoryWithRetry(Paths.InstallDir, 15);
                        if (!filesClean) warnings.Add("程序文件未能完全删除：" + Paths.InstallDir);
                    }
                }

                bool dataClean = true;
                if (removeData)
                {
                    Report(progress, 85, "正在删除设置与日志…");
                    _logDisabled = true;
                    dataClean = DeleteDirectoryWithRetry(Paths.DataDir, 10);
                    if (!dataClean)
                    {
                        _logDisabled = false;
                        warnings.Add("设置与日志未能完全删除：" + Paths.DataDir);
                        Log("WARN", warnings[warnings.Count - 1]);
                    }
                }

                if (!serviceRemoved || !filesClean || !dataClean)
                {
                    error = string.Join("；", warnings.ToArray());
                    return false;
                }
                if (warnings.Count > 0)
                {
                    // Non-fatal (for example a shortcut could not be removed).
                    Log("WARN", string.Join("；", warnings.ToArray()));
                }
                Log("INFO", "卸载成功");
                Report(progress, 100, "卸载完成");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log("ERROR", "卸载异常：" + ex);
                return false;
            }
        }

        private static bool RemoveServiceDirect(out string error)
        {
            error = "";
            try
            {
                string stopError;
                if (!StopExistingService(out stopError))
                {
                    error = stopError;
                    return false;
                }
                bool running;
                if (!BatteryChargeLimit.Core.ServiceInstaller.IsInstalled(out running)) return true;
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), "delete " + AppInfo.ServiceName);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process process = Process.Start(psi))
                {
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit(15000);
                }
                for (int i = 0; i < 40; i++)
                {
                    if (!BatteryChargeLimit.Core.ServiceInstaller.IsInstalled(out running)) return true;
                    Thread.Sleep(250);
                }
                error = "服务仍存在（可能已标记为删除，请稍后重试或重启）";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void DeleteShortcuts()
        {
            string product = AppInfo.ProductName + ".lnk";
            string desktopCommon = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            string desktopUser = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string startCommon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
            string startUser = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
            foreach (string directory in new string[] { desktopCommon, desktopUser, startCommon, startUser })
            {
                if (string.IsNullOrEmpty(directory)) continue;
                string link = Path.Combine(directory, product);
                try
                {
                    if (File.Exists(link)) File.Delete(link);
                }
                catch (Exception ex) { Log("WARN", "删除快捷方式失败：" + link + "：" + ex.Message); }
            }
        }

        private static void DeleteInstallDirExceptSelf(string keepFile)
        {
            try
            {
                foreach (string file in Directory.GetFiles(Paths.InstallDir))
                {
                    if (string.Equals(file, keepFile, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(file); } catch { }
                }
                foreach (string dir in Directory.GetDirectories(Paths.InstallDir))
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
            catch (Exception ex) { Log("WARN", "预清理安装目录失败：" + ex.Message); }
        }

        private static bool DeleteDirectoryWithRetry(string directory, int attempts)
        {
            if (!Directory.Exists(directory)) return true;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    Directory.Delete(directory, true);
                    return true;
                }
                catch { Thread.Sleep(350); }
            }
            return !Directory.Exists(directory);
        }

        private static void ScheduleSelfCleanup(string directory, string currentExe)
        {
            // The running Setup has to remove itself; let a hidden cmd wait a moment
            // for this process to exit, then delete the copied Setup exe and folder.
            string command = string.Format("/c ping -n 3 127.0.0.1 >nul & del /f /q \"{0}\" & rmdir /s /q \"{1}\"", currentExe, directory.TrimEnd('\\'));
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), command);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch (Exception ex) { Log("WARN", "安排自清理失败：" + ex.Message); }
        }

        public static bool LaunchApp()
        {
            try
            {
                if (!File.Exists(Paths.InstallExe)) return false;
                // Launch through the shell so the app runs with the user's normal token.
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + Paths.InstallExe + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }
    }
}
