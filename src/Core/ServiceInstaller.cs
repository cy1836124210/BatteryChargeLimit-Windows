using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace BatteryChargeLimit.Core
{
    /// <summary>Installs, removes and inspects the LocalSystem guard service using sc.exe.</summary>
    public static class ServiceInstaller
    {
        public static bool IsInstalled(out bool running)
        {
            running = false;
            bool installed = false;
            try
            {
                ServiceController[] services = ServiceController.GetServices();
                foreach (ServiceController sc in services)
                {
                    using (sc)
                    {
                        if (string.Equals(sc.ServiceName, AppInfo.ServiceName, StringComparison.OrdinalIgnoreCase))
                        {
                            installed = true;
                            running = (sc.Status == ServiceControllerStatus.Running ||
                                       sc.Status == ServiceControllerStatus.StartPending);
                            break;
                        }
                    }
                }
            }
            catch { }
            return installed;
        }

        public static string GetStatusText(out bool installed)
        {
            bool running;
            installed = IsInstalled(out running);
            if (!installed) return "未安装";
            try
            {
                using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                {
                    switch (sc.Status)
                    {
                        case ServiceControllerStatus.Running: return "运行中";
                        case ServiceControllerStatus.Stopped: return "已停止";
                        case ServiceControllerStatus.StartPending: return "正在启动";
                        case ServiceControllerStatus.StopPending: return "正在停止";
                        case ServiceControllerStatus.Paused: return "已暂停";
                        default: return sc.Status.ToString();
                    }
                }
            }
            catch
            {
                return running ? "运行中" : "已停止";
            }
        }

        /// <summary>Waits until the service is accepting pipe connections.</summary>
        public static bool WaitForPipe(int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                bool connected;
                PipeRequest request = new PipeRequest();
                request.Cmd = "status";
                ServiceClient.Send(request, out connected, 450);
                if (connected) return true;
                Thread.Sleep(250);
            }
            return false;
        }

        /// <summary>
        /// Installs the guard service for the default/registered install directory.
        /// Must run elevated. Never throws.
        /// </summary>
        public static bool InstallAndStart(bool limitProvided, int limit, out string error)
        {
            return InstallAndStart(limitProvided, limit, null, out error);
        }

        /// <summary>
        /// Copies the current executable to targetDir (unless already there), writes
        /// initial settings, registers the service at targetDir and starts it.
        /// Setup passes its user-selected directory via --dir; in-app repair leaves
        /// targetDir null and uses the registered/default directory.
        /// Must run elevated. Never throws.
        /// </summary>
        public static bool InstallAndStart(bool limitProvided, int limit, string targetDir, out string error)
        {
            error = "";
            try
            {
                Paths.EnsureDataDir();
                LogInstaller("INFO", string.Format("开始安装守护服务（版本 {0}，limitProvided={1}, limit={2}）",
                    AppInfo.Version, limitProvided, limit));

                if (limitProvided && !Protocol.IsSupportedPercent(limit))
                {
                    error = "不支持的充电上限：" + limit + "%（可选 40 / 50 / 60 / 70 / 80 / 100）";
                    LogInstaller("ERROR", error);
                    return false;
                }

                string sourceExe = Assembly.GetExecutingAssembly().Location;
                string sourceDir = Path.GetDirectoryName(sourceExe);
                string installDir = string.IsNullOrWhiteSpace(targetDir) ? Paths.InstallDir : Path.GetFullPath(targetDir);
                if (installDir.Length > 3) installDir = installDir.TrimEnd('\\', '/');
                string targetExe = Path.Combine(installDir, "BatteryChargeLimit.exe");
                string targetCli = Path.Combine(installDir, "bcl.exe");

                bool running;
                bool installedBefore = IsInstalled(out running);
                if (installedBefore)
                {
                    string stopError;
                    if (!StopService(TimeSpan.FromSeconds(15), out stopError))
                    {
                        error = "无法停止现有守护服务：" + stopError;
                        LogInstaller("ERROR", error);
                        return false;
                    }
                }

                bool copyNeeded = !string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase);
                if (copyNeeded)
                {
                    try
                    {
                        if (!Directory.Exists(installDir)) Directory.CreateDirectory(installDir);
                        CopyWithRetry(sourceExe, targetExe);
                        LogInstaller("INFO", "已复制主程序到 " + targetExe);

                        string sourceCli = Path.Combine(sourceDir, "bcl.exe");
                        if (File.Exists(sourceCli) && !string.Equals(Path.GetFullPath(sourceCli), Path.GetFullPath(targetCli), StringComparison.OrdinalIgnoreCase))
                        {
                            CopyWithRetry(sourceCli, targetCli);
                            LogInstaller("INFO", "已复制命令行工具到 " + targetCli);
                        }
                    }
                    catch (Exception ex)
                    {
                        error = "复制程序文件失败（请先关闭正在运行的程序）：" + ex.Message;
                        LogInstaller("ERROR", error);
                        return false;
                    }
                }

                // Settings: preserve an existing valid choice; create defaults on first install.
                string settingsError;
                AppSettings settings = SettingsStore.Load(out settingsError);
                bool needSave = !SettingsStore.Exists || !string.IsNullOrEmpty(settingsError);
                if (limitProvided)
                {
                    settings.LimitPercent = limit;
                    needSave = true;
                }
                if (needSave)
                {
                    SettingsStore.Save(settings);
                    LogInstaller("INFO", string.Format("已写入设置：上限 {0}%，自动应用 {1}", settings.LimitPercent, settings.AutoApply));
                }

                string binPath = "\"" + targetExe + "\" --service";
                string createArgs = "create " + AppInfo.ServiceName
                    + " binPath= \"" + binPath.Replace("\"", "\\\"") + "\""
                    + " start= auto"
                    + " DisplayName= \"" + AppInfo.ServiceDisplayName + "\"";

                int exitCode;
                string output;
                if (!installedBefore)
                {
                    output = RunSc(createArgs, out exitCode);
                    LogInstaller("SC", "create => " + exitCode + " | " + output);
                    if (exitCode != 0)
                    {
                        error = "创建服务失败（sc create 退出码 " + exitCode + "）：" + output;
                        LogInstaller("ERROR", error);
                        return false;
                    }
                }
                else
                {
                    string configArgs = "config " + AppInfo.ServiceName
                        + " binPath= \"" + binPath.Replace("\"", "\\\"") + "\""
                        + " start= auto"
                        + " DisplayName= \"" + AppInfo.ServiceDisplayName + "\"";
                    output = RunSc(configArgs, out exitCode);
                    LogInstaller("SC", "config => " + exitCode + " | " + output);
                    if (exitCode != 0)
                    {
                        error = "更新服务配置失败（sc config 退出码 " + exitCode + "）：" + output;
                        LogInstaller("ERROR", error);
                        return false;
                    }
                }

                // Best-effort polish: description and automatic restart on failure.
                output = RunSc("description " + AppInfo.ServiceName + " \"" + AppInfo.ServiceDescription + "\"", out exitCode);
                LogInstaller("SC", "description => " + exitCode + " | " + output);
                output = RunSc("failure " + AppInfo.ServiceName + " reset= 86400 actions= restart/5000/restart/15000/restart/30000", out exitCode);
                LogInstaller("SC", "failure => " + exitCode + " | " + output);

                output = RunSc("start " + AppInfo.ServiceName, out exitCode);
                LogInstaller("SC", "start => " + exitCode + " | " + output);

                bool started = WaitForServiceState(true, 20000);
                if (!started)
                {
                    string statusText;
                    bool dummy;
                    statusText = GetStatusText(out dummy);
                    error = "守护服务未能启动（状态：" + statusText + "，sc start 退出码 " + exitCode + "）。详情见 " + Paths.InstallLogPath + " 与 " + Paths.LogPath;
                    LogInstaller("ERROR", error);
                    return false;
                }

                if (!WaitForPipe(20000))
                {
                    error = "服务进程已启动，但本机通信管道未就绪。详情见 " + Paths.LogPath;
                    LogInstaller("ERROR", error);
                    return false;
                }

                LogInstaller("INFO", "守护服务安装并启动成功");
                return true;
            }
            catch (Exception ex)
            {
                error = "安装守护服务失败：" + ex.Message;
                LogInstaller("ERROR", error + Environment.NewLine + ex);
                return false;
            }
        }

        /// <summary>Stops and removes the service. Must run elevated. Never throws.</summary>
        public static bool Uninstall(out string error)
        {
            error = "";
            try
            {
                Paths.EnsureDataDir();
                LogInstaller("INFO", "开始卸载守护服务");
                bool running;
                if (!IsInstalled(out running))
                {
                    LogInstaller("INFO", "守护服务未安装，无需卸载");
                    return true;
                }

                string stopError;
                if (!StopService(TimeSpan.FromSeconds(15), out stopError))
                {
                    error = "停止守护服务失败：" + stopError;
                    LogInstaller("ERROR", error);
                    return false;
                }

                int exitCode;
                string output = RunSc("delete " + AppInfo.ServiceName, out exitCode);
                LogInstaller("SC", "delete => " + exitCode + " | " + output);
                if (exitCode != 0 && exitCode != 1060 && exitCode != 1072)
                {
                    error = "删除服务失败（sc delete 退出码 " + exitCode + "）：" + output;
                    LogInstaller("ERROR", error);
                    return false;
                }

                DateTime deadline = DateTime.UtcNow.AddSeconds(12);
                while (DateTime.UtcNow < deadline)
                {
                    bool dummy;
                    if (!IsInstalled(out dummy)) break;
                    Thread.Sleep(300);
                }
                bool stillInstalled;
                bool dummy2;
                stillInstalled = IsInstalled(out dummy2);
                if (stillInstalled)
                {
                    error = "服务已被标记删除，但系统尚未完成清理，请稍后重试或重启电脑";
                    LogInstaller("ERROR", error);
                    return false;
                }

                LogInstaller("INFO", "守护服务已卸载");
                return true;
            }
            catch (Exception ex)
            {
                error = "卸载守护服务失败：" + ex.Message;
                LogInstaller("ERROR", error + Environment.NewLine + ex);
                return false;
            }
        }

        /// <summary>A stopped service process can keep its image locked for a moment while SCM finalizes it.</summary>
        private static void CopyWithRetry(string source, string destination)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                try
                {
                    File.Copy(source, destination, true);
                    return;
                }
                catch (IOException ex) { last = ex; }
                catch (UnauthorizedAccessException ex) { last = ex; }
                Thread.Sleep(350);
            }
            throw last ?? new IOException("复制文件失败：" + destination);
        }

        private static bool StopService(TimeSpan timeout, out string error)
        {
            error = "";
            bool running;
            if (!IsInstalled(out running)) return true;
            try
            {
                using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                {
                    if (sc.Status == ServiceControllerStatus.Stopped) return true;
                    if (sc.Status != ServiceControllerStatus.StopPending)
                    {
                        try { sc.Stop(); }
                        catch (InvalidOperationException) { }
                    }
                    try
                    {
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, timeout);
                    }
                    catch (System.ServiceProcess.TimeoutException)
                    {
                        error = "等待服务停止超时";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool WaitForServiceState(bool wantRunning, int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                    {
                        sc.Refresh();
                        if (wantRunning && sc.Status == ServiceControllerStatus.Running) return true;
                        if (!wantRunning && sc.Status == ServiceControllerStatus.Stopped) return true;
                    }
                }
                catch { }
                Thread.Sleep(300);
            }
            return false;
        }

        /// <summary>Runs sc.exe with redirected output and returns the decoded output.</summary>
        private static string RunSc(string arguments, out int exitCode)
        {
            exitCode = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.SystemDirectory, "sc.exe");
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.Default;
                psi.StandardErrorEncoding = Encoding.Default;
                using (Process process = Process.Start(psi))
                {
                    string stdout = process.StandardOutput.ReadToEnd();
                    string stderr = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(20000))
                    {
                        try { process.Kill(); } catch { }
                        exitCode = -2;
                        return "sc.exe 超时";
                    }
                    exitCode = process.ExitCode;
                    string combined = ((stdout ?? "") + " " + (stderr ?? "")).Trim();
                    return combined.Replace("\r", " ").Replace("\n", " ");
                }
            }
            catch (Exception ex)
            {
                return "无法运行 sc.exe：" + ex.Message;
            }
        }

        /// <summary>Starts the same executable elevated (UAC) for service install/uninstall from the GUI.</summary>
        public static bool RunElevatedSelf(string arguments, out int exitCode, out string error)
        {
            exitCode = -1;
            error = "";
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = arguments;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process process = Process.Start(psi))
                {
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                }
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) error = "已取消管理员授权";
                else error = "无法请求管理员权限：" + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = "无法启动提权助手：" + ex.Message;
                return false;
            }
        }

        private static void LogInstaller(string level, string message)
        {
            GuardLog.WriteTo(Paths.InstallLogPath, level, message);
        }
    }
}
