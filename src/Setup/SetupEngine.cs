using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// Self-contained installer engine. The payload (app, CLI, LICENSE, DISCLAIMER) is
    /// embedded in the Setup exe, so no archive or network access is needed. The target
    /// directory is chosen by the user (--dir for silent mode) and recorded in the
    /// standard uninstall entry so every component resolves the same location.
    /// </summary>
    internal static class SetupEngine
    {
        public const string SetupExeName = "BatteryChargeLimit.Setup.exe";
        private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit";
        private const string PayloadApp = "Payload.BatteryChargeLimit.exe";
        private const string PayloadCli = "Payload.bcl.exe";
        private const string PayloadLicense = "Payload.LICENSE";
        private const string PayloadDisclaimer = "Payload.DISCLAIMER.md";

        // Files the installer itself owns. Uninstall removes only these, never other
        // files a user may have placed in the chosen installation folder.
        private static readonly string[] OwnedFileNames = new string[]
        {
            "BatteryChargeLimit.exe", "bcl.exe", SetupExeName, "LICENSE", "DISCLAIMER.md"
        };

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

        // ------------------------------------------------------------------ path helpers

        public static string DefaultInstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BatteryChargeLimit"); }
        }

        /// <summary>InstallLocation saved by a previous installation, or empty.</summary>
        public static string GetRegisteredInstallDir()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallRegistryPath))
                {
                    if (key != null)
                    {
                        string dir = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            string trimmed = dir.Trim().Trim('"');
                            try { trimmed = NormalizeDir(Path.GetFullPath(trimmed)); } catch { }
                            return trimmed;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Validates a user-entered directory. Returns a normalized absolute path
        /// without a trailing separator (except for a drive root, which is rejected).
        /// </summary>
        public static bool ValidateInstallDir(string raw, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string s = (raw ?? "").Trim().Trim('"').Trim();
            if (s.Length == 0) { error = "安装目录不能为空，请输入一个文件夹路径。"; return false; }
            if (s.Length > 180) { error = "安装路径过长，请选择较短的路径。"; return false; }

            string full;
            try { full = Path.GetFullPath(s); }
            catch (Exception ex) { error = "安装路径格式无效：" + ex.Message; return false; }

            if (!Path.IsPathRooted(s)) { error = "请输入完整的绝对路径，例如 D:\\software\\UserApps\\BatteryChargeLimit。"; return false; }
            string root = Path.GetPathRoot(full);
            string trimmed = full.Length > root.Length ? full.TrimEnd('\\', '/') : full;
            if (string.Equals(trimmed.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                error = "不能直接安装到磁盘根目录，请选择一个子文件夹。";
                return false;
            }
            if (File.Exists(trimmed)) { error = "目标路径是一个文件，请选择文件夹。"; return false; }

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(windows) && (IsSameDir(trimmed, windows) || IsUnder(trimmed, windows)))
            {
                error = "不能安装到 Windows 系统目录，请选择其它文件夹。";
                return false;
            }
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (IsSameDir(trimmed, programFiles) || IsSameDir(trimmed, programFilesX86))
            {
                error = "不能直接安装到 Program Files 根目录，请使用其下的子文件夹。";
                return false;
            }
            normalized = trimmed;
            return true;
        }

        /// <summary>Directory used for a new installation when no explicit path was supplied.</summary>
        public static string ResolveInstallDir(string requested)
        {
            string normalized;
            string error;
            if (!string.IsNullOrWhiteSpace(requested) && ValidateInstallDir(requested, out normalized, out error)) return normalized;
            string registered = GetRegisteredInstallDir();
            if (registered.Length > 0) return registered;
            return DefaultInstallDir;
        }

        public static string ResolveUninstallDir(string requested)
        {
            string normalized;
            string error;
            if (!string.IsNullOrWhiteSpace(requested) && ValidateInstallDir(requested, out normalized, out error)) return normalized;
            string registered = GetRegisteredInstallDir();
            if (registered.Length > 0) return registered;
            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (!string.IsNullOrEmpty(exeDir) && File.Exists(Path.Combine(exeDir, "BatteryChargeLimit.exe"))) return NormalizeDir(exeDir);
            return DefaultInstallDir;
        }

        private static string NormalizeDir(string full)
        {
            try
            {
                string root = Path.GetPathRoot(full);
                full = Path.GetFullPath(full);
                if (root != null && full.Length > root.Length) full = full.TrimEnd('\\', '/');
                return full;
            }
            catch { return full; }
        }

        private static string NormalizeForCompare(string path)
        {
            try
            {
                string full = Path.GetFullPath(path ?? "");
                if (full.Length > 3) full = full.TrimEnd('\\', '/');
                return full;
            }
            catch { return path ?? ""; }
        }

        private static bool IsSameDir(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(NormalizeForCompare(a), NormalizeForCompare(b), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsUnder(string child, string parent)
        {
            if (string.IsNullOrEmpty(child) || string.IsNullOrEmpty(parent)) return false;
            string c = NormalizeForCompare(child);
            string p = NormalizeForCompare(parent);
            return c.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ detection

        public static bool IsInstalled()
        {
            try
            {
                string registered = GetRegisteredInstallDir();
                if (registered.Length > 0 && File.Exists(Path.Combine(registered, "BatteryChargeLimit.exe"))) return true;
                if (File.Exists(Path.Combine(DefaultInstallDir, "BatteryChargeLimit.exe"))) return true;
                string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrEmpty(exeDir) && File.Exists(Path.Combine(exeDir, "BatteryChargeLimit.exe"))) return true;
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
            string[] candidates = new string[]
            {
                Path.Combine(GetRegisteredInstallDir(), "BatteryChargeLimit.exe"),
                Path.Combine(DefaultInstallDir, "BatteryChargeLimit.exe"),
                Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "BatteryChargeLimit.exe")
            };
            foreach (string candidate in candidates)
            {
                try
                {
                    if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                    {
                        FileVersionInfo info = FileVersionInfo.GetVersionInfo(candidate);
                        if (!string.IsNullOrEmpty(info.ProductVersion)) return info.ProductVersion;
                        if (!string.IsNullOrEmpty(info.FileVersion)) return info.FileVersion;
                    }
                }
                catch { }
            }
            return "";
        }

        public static bool IsServiceInstalled()
        {
            bool running;
            return BatteryChargeLimit.Core.ServiceInstaller.IsInstalled(out running);
        }

        // ------------------------------------------------------------------ install

        public static bool Install(bool createDesktopShortcut, bool createStartMenuShortcut, string requestedInstallDir, Action<int, string> progress, out string error)
        {
            error = "";
            _logDisabled = false;
            try
            {
                string installDir;
                if (string.IsNullOrWhiteSpace(requestedInstallDir))
                {
                    installDir = ResolveInstallDir(null);
                }
                else if (!ValidateInstallDir(requestedInstallDir, out installDir, out error))
                {
                    Log("ERROR", "安装目录无效：" + error);
                    return false;
                }

                string previousDir = GetRegisteredInstallDir();
                if (previousDir.Length == 0)
                {
                    string defaultExe = Path.Combine(DefaultInstallDir, "BatteryChargeLimit.exe");
                    if (File.Exists(defaultExe)) previousDir = DefaultInstallDir;
                }

                Paths.EnsureDataDir();
                Log("INFO", string.Format("安装开始：Setup v{0}，来源 {1}，目标 {2}，旧目录 {3}",
                    AppInfo.Version, Assembly.GetExecutingAssembly().Location, installDir, previousDir));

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
                if (!Directory.Exists(installDir)) Directory.CreateDirectory(installDir);
                ExtractPayload(PayloadApp, Path.Combine(installDir, "BatteryChargeLimit.exe"));
                ExtractPayload(PayloadCli, Path.Combine(installDir, "bcl.exe"));
                ExtractPayload(PayloadLicense, Path.Combine(installDir, "LICENSE"));
                ExtractPayload(PayloadDisclaimer, Path.Combine(installDir, "DISCLAIMER.md"));
                Log("INFO", "已释放内嵌程序到 " + installDir);

                Report(progress, 55, "正在注册并启动后台守护服务…");
                string helperError;
                string helperArgs = "--install-service --dir \"" + installDir + "\"";
                if (!RunInstalledHelper(Path.Combine(installDir, "BatteryChargeLimit.exe"), helperArgs, out helperError))
                {
                    error = "无法注册或启动后台守护服务：" + helperError;
                    Log("ERROR", error);
                    return false;
                }

                Report(progress, 75, "正在创建桌面和开始菜单快捷方式…");
                string shortcutError;
                if (!CreateShortcuts(createDesktopShortcut, createStartMenuShortcut, installDir, out shortcutError))
                {
                    error = "无法创建快捷方式：" + shortcutError;
                    Log("ERROR", error);
                    return false;
                }

                Report(progress, 88, "正在写入卸载信息…");
                CopySelfToInstallDir(installDir);
                RegisterUninstallEntry(installDir);

                // If this was an upgrade/move from another folder, remove only the
                // files we own there; unrelated files are left untouched.
                if (previousDir.Length > 0 && !IsSameDir(previousDir, installDir))
                {
                    Log("INFO", "正在清理旧安装目录中的本软件文件：" + previousDir);
                    CleanupOldInstallDir(previousDir, installDir);
                }

                Log("INFO", "安装成功，安装目录=" + installDir);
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
                    if (process.MainWindowHandle == IntPtr.Zero) continue; // service/background without a window
                    string path = "";
                    try { path = process.MainModule != null ? process.MainModule.FileName : ""; } catch { }
                    string title = process.MainWindowTitle ?? "";
                    bool ours = title.IndexOf("电池充电上限", StringComparison.Ordinal) >= 0 || path.IndexOf("BatteryChargeLimit.exe", StringComparison.OrdinalIgnoreCase) >= 0;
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

        private static bool RunInstalledHelper(string helperExe, string arguments, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrEmpty(helperExe) || !File.Exists(helperExe))
                {
                    error = "找不到已安装的主程序：" + helperExe;
                    return false;
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = helperExe;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process process = Process.Start(psi))
                {
                    if (!process.WaitForExit(90000))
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

        private static void AddUniqueDirectory(List<string> dirs, string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                string full = NormalizeDir(dir);
                if (!Directory.Exists(full)) return;
                foreach (string existing in dirs)
                {
                    if (IsSameDir(existing, full)) return;
                }
                dirs.Add(full);
            }
            catch { }
        }

        private static string[] GetDesktopDirectories()
        {
            List<string> dirs = new List<string>();
            AddUniqueDirectory(dirs, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            // Important on systems with a redirected desktop (e.g. D:\files\desktop):
            // the public desktop may not be what the user actually sees.
            AddUniqueDirectory(dirs, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            return dirs.ToArray();
        }

        private static string[] GetStartMenuDirectories()
        {
            List<string> dirs = new List<string>();
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
            if (!string.IsNullOrEmpty(common)) AddUniqueDirectory(dirs, Path.Combine(common, "Programs"));
            string user = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
            if (!string.IsNullOrEmpty(user)) AddUniqueDirectory(dirs, Path.Combine(user, "Programs"));
            return dirs.ToArray();
        }

        private static bool CreateShortcuts(bool desktop, bool startMenu, string installDir, out string error)
        {
            error = "";
            try
            {
                string target = Path.Combine(installDir, "BatteryChargeLimit.exe");
                int requested = 0;
                int created = 0;
                List<string> failures = new List<string>();
                if (desktop)
                {
                    foreach (string dir in GetDesktopDirectories())
                    {
                        requested++;
                        try { CreateOneShortcut(dir, target); created++; }
                        catch (Exception ex) { failures.Add(dir + "：" + ex.Message); Log("WARN", "创建桌面快捷方式失败：" + dir + "：" + ex.Message); }
                    }
                }
                if (startMenu)
                {
                    foreach (string dir in GetStartMenuDirectories())
                    {
                        requested++;
                        try { CreateOneShortcut(dir, target); created++; }
                        catch (Exception ex) { failures.Add(dir + "：" + ex.Message); Log("WARN", "创建开始菜单快捷方式失败：" + dir + "：" + ex.Message); }
                    }
                }
                if (requested == 0)
                {
                    if (!desktop && !startMenu) { Log("INFO", "未请求创建快捷方式"); return true; }
                    error = "找不到可写入的桌面或开始菜单目录";
                    return false;
                }
                if (created == 0)
                {
                    error = failures.Count > 0 ? string.Join("；", failures.ToArray()) : "无法创建快捷方式";
                    return false;
                }
                Log("INFO", string.Format("快捷方式：桌面={0}，开始菜单={1}，成功 {2}/{3}", desktop, startMenu, created, requested));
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
                try { File.SetAttributes(linkPath, FileAttributes.Normal); File.Delete(linkPath); } catch { }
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

        private static void CopySelfToInstallDir(string installDir)
        {
            string source = Assembly.GetExecutingAssembly().Location;
            string target = Path.Combine(installDir, SetupExeName);
            if (IsSameDir(source, target)) return;
            byte[] data = File.ReadAllBytes(source);
            WriteBytesWithRetry(target, data);
            Log("INFO", "已复制卸载程序到 " + target);
        }

        private static void RegisterUninstallEntry(string installDir)
        {
            long totalBytes = 0;
            foreach (string name in OwnedFileNames)
            {
                try
                {
                    string file = Path.Combine(installDir, name);
                    if (File.Exists(file)) totalBytes += new FileInfo(file).Length;
                }
                catch { }
            }
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegistryPath))
            {
                if (key == null) throw new InvalidOperationException("无法写入卸载注册表项");
                string setupPath = Path.Combine(installDir, SetupExeName);
                string appExe = Path.Combine(installDir, "BatteryChargeLimit.exe");
                key.SetValue("DisplayName", AppInfo.ProductName);
                key.SetValue("DisplayVersion", AppInfo.Version);
                key.SetValue("Publisher", "Battery Charge Limit");
                key.SetValue("DisplayIcon", appExe + ",0");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("UninstallString", "\"" + setupPath + "\" --uninstall");
                key.SetValue("QuietUninstallString", "\"" + setupPath + "\" --uninstall --silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("EstimatedSize", (int)Math.Max(1, totalBytes / 1024), RegistryValueKind.DWord);
                key.SetValue("Comments", "小米 / 红米笔记本充电上限、固件回读与后台自动守护（Windows 版）");
            }
            Log("INFO", "已注册卸载信息，InstallLocation=" + installDir);
        }

        private static void UnregisterUninstallEntry()
        {
            try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegistryPath, false); }
            catch (Exception ex) { Log("WARN", "删除卸载注册表项失败：" + ex.Message); }
        }

        private static void CleanupOldInstallDir(string oldDir, string newDir)
        {
            try
            {
                if (string.IsNullOrEmpty(oldDir) || IsSameDir(oldDir, newDir)) return;
                string root = Path.GetPathRoot(oldDir);
                if (string.Equals(NormalizeForCompare(oldDir), NormalizeForCompare(root), StringComparison.OrdinalIgnoreCase)) return;
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(windows) && (IsSameDir(oldDir, windows) || IsUnder(oldDir, windows))) return;
                if (!Directory.Exists(oldDir)) return;
                bool ok = DeleteOwnedFiles(oldDir, null);
                TryRemoveEmptyDirectory(oldDir);
                Log(ok ? "INFO" : "WARN", "清理旧安装目录 " + oldDir + (ok ? " 完成" : " 时有文件未能删除"));
            }
            catch (Exception ex) { Log("WARN", "清理旧安装目录失败：" + ex.Message); }
        }

        // ------------------------------------------------------------------ uninstall

        public static bool Uninstall(bool removeData, string requestedInstallDir, Action<int, string> progress, out string error)
        {
            error = "";
            _logDisabled = false;
            var warnings = new List<string>();
            try
            {
                string installDir = ResolveUninstallDir(requestedInstallDir);
                Log("INFO", "卸载开始：Setup v" + AppInfo.Version + "，安装目录 " + installDir);
                Report(progress, 10, "正在关闭正在运行的程序…");
                CloseRunningInstances();

                Report(progress, 25, "正在停止并移除后台守护服务…");
                bool serviceRemoved = true;
                string helperExe = Path.Combine(installDir, "BatteryChargeLimit.exe");
                if (File.Exists(helperExe))
                {
                    string helperError;
                    if (!RunInstalledHelper(helperExe, "--uninstall-service", out helperError))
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
                bool selfInsideInstallDir = IsUnder(currentExe, installDir);
                bool filesClean = true;
                if (Directory.Exists(installDir))
                {
                    // Remove ONLY files this installer owns. Other user files in the
                    // directory are never touched, and the folder is removed only if empty.
                    filesClean = DeleteOwnedFiles(installDir, selfInsideInstallDir ? currentExe : null);
                    if (!filesClean) warnings.Add("部分程序文件未能删除：" + installDir);
                    if (selfInsideInstallDir)
                    {
                        ScheduleSelfCleanup(installDir, currentExe);
                        Log("INFO", "已安排退出后清理自身与空目录：" + installDir);
                    }
                    else
                    {
                        TryRemoveEmptyDirectory(installDir);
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
                    if (File.Exists(link))
                    {
                        File.SetAttributes(link, FileAttributes.Normal);
                        File.Delete(link);
                    }
                }
                catch (Exception ex) { Log("WARN", "删除快捷方式失败：" + link + "：" + ex.Message); }
            }
        }

        private static bool DeleteOwnedFiles(string installDir, string skipFile)
        {
            bool allDeleted = true;
            foreach (string name in OwnedFileNames)
            {
                string path = Path.Combine(installDir, name);
                if (!File.Exists(path)) continue;
                if (!string.IsNullOrEmpty(skipFile) && IsSameDir(path, skipFile)) continue;
                bool deleted = false;
                for (int i = 0; i < 15; i++)
                {
                    try
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                        File.Delete(path);
                        if (!File.Exists(path)) { deleted = true; break; }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    Thread.Sleep(300);
                }
                if (!deleted)
                {
                    allDeleted = false;
                    Log("WARN", "无法删除程序文件：" + path);
                }
            }
            return allDeleted;
        }

        private static void TryRemoveEmptyDirectory(string directory)
        {
            for (int i = 0; i < 8; i++)
            {
                if (!Directory.Exists(directory)) return;
                try
                {
                    Directory.Delete(directory, false); // non-recursive: never delete unrelated files
                    return;
                }
                catch (IOException) { Thread.Sleep(250); }
                catch (UnauthorizedAccessException) { Thread.Sleep(250); }
            }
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
            // Remove the running Setup exe after exit, then remove the folder only if
            // it is empty (rmdir without /s) so unrelated user files are preserved.
            string command = string.Format("/c ping -n 3 127.0.0.1 >nul & del /f /q \"{0}\" & rmdir /q \"{1}\"", currentExe, directory.TrimEnd('\\'));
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

        public static bool LaunchApp(string installDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(installDir)) installDir = ResolveInstallDir(null);
                string exe = Path.Combine(installDir, "BatteryChargeLimit.exe");
                if (!File.Exists(exe)) return false;
                // Launch through the shell so the app runs with the user's normal token.
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + exe + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }
    }
}
