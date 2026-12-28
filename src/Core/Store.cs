using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace BatteryChargeLimit.Core
{
    public static class AppInfo
    {
        public const string Version = "1.1.0";
        public const string ProductName = "电池充电上限";
        public const string EnglishName = "Battery Charge Limit";
        public const string PipeName = "BatteryChargeLimit.Pipe";
        public const string ServiceName = "BatteryChargeLimitGuard";
        public const string ServiceDisplayName = "Battery Charge Limit Guard";
        public const string ServiceDescription = "持续校验并自动应用电池充电上限；在开机、休眠唤醒或电源切换后自动恢复设定值。";
    }

    public static class Paths
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BatteryChargeLimit");
        public static readonly string SettingsPath = Path.Combine(DataDir, "settings.json");
        public static readonly string StatusPath = Path.Combine(DataDir, "status.json");
        public static readonly string LogPath = Path.Combine(DataDir, "guard.log");
        public static readonly string InstallLogPath = Path.Combine(DataDir, "install.log");

        // The installer can put the program in any directory; keep the chosen
        // location in the standard uninstall entry so every process (GUI, service
        // helper, Setup) resolves the same folder.
        public static readonly string InstallDir = ResolveInstallDir();
        public static readonly string InstallExe = Path.Combine(InstallDir, "BatteryChargeLimit.exe");
        public static readonly string InstallCli = Path.Combine(InstallDir, "bcl.exe");

        private static string ResolveInstallDir()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit"))
                {
                    if (key != null)
                    {
                        string dir = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            string full = Path.GetFullPath(dir.Trim().Trim('"'));
                            if (full.Length > 3) full = full.TrimEnd('\\', '/');
                            return full;
                        }
                    }
                }
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BatteryChargeLimit");
        }

        public static void EnsureDataDir()
        {
            if (!Directory.Exists(DataDir)) Directory.CreateDirectory(DataDir);
        }
    }

    public static class TimeUtil
    {
        public static long NowMs()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        public static string FormatLocal(long unixMs)
        {
            if (unixMs <= 0) return "—";
            return DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        }
    }

    public static class Json
    {
        public static string Serialize(object value)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            return serializer.Serialize(value);
        }

        public static T Deserialize<T>(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            return serializer.Deserialize<T>(json);
        }
    }

    public static class AtomicFile
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void WriteAllText(string path, string content)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);

            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, content, Utf8NoBom);
            try
            {
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, null);
                    }
                    catch
                    {
                        File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }

    public static class SettingsStore
    {
        public static bool Exists
        {
            get { return File.Exists(Paths.SettingsPath); }
        }

        /// <summary>Loads settings. Never throws; falls back to safe defaults and reports the problem.</summary>
        public static AppSettings Load(out string error)
        {
            error = "";
            AppSettings settings = new AppSettings();
            string raw = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (!File.Exists(Paths.SettingsPath)) return settings;
                    raw = File.ReadAllText(Paths.SettingsPath, new UTF8Encoding(false));
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        error = "配置文件为空，已使用默认设置（80%，自动应用开启）";
                        return settings;
                    }
                    AppSettings parsed = Json.Deserialize<AppSettings>(raw);
                    if (parsed != null)
                    {
                        settings.LimitPercent = parsed.LimitPercent;
                        settings.AutoApply = parsed.AutoApply;
                    }
                    break;
                }
                catch (IOException)
                {
                    if (attempt == 2)
                    {
                        error = "读取配置文件失败，已使用默认设置（80%，自动应用开启）";
                        return settings;
                    }
                    System.Threading.Thread.Sleep(60);
                }
                catch (Exception ex)
                {
                    error = "配置文件格式无效，已使用默认设置（80%，自动应用开启）：" + ex.Message;
                    return settings;
                }
            }

            if (!Protocol.IsSupportedPercent(settings.LimitPercent))
            {
                error = string.Format("配置文件中的上限 {0}% 不受支持，已回退为 80%", settings.LimitPercent);
                settings.LimitPercent = 80;
            }
            return settings;
        }

        public static AppSettings Load()
        {
            string error;
            return Load(out error);
        }

        public static void Save(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            if (!Protocol.IsSupportedPercent(settings.LimitPercent)) settings.LimitPercent = 80;
            Paths.EnsureDataDir();
            string json = Json.Serialize(settings);
            AtomicFile.WriteAllText(Paths.SettingsPath, json + Environment.NewLine);
        }
    }

    /// <summary>Lightweight append-only log with one rotation. Never throws into callers.</summary>
    public static class GuardLog
    {
        private static readonly object Sync = new object();
        private const long MaxBytes = 1024 * 1024;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void Write(string level, string message)
        {
            WriteTo(Paths.LogPath, level, message);
        }

        public static void WriteTo(string filePath, string level, string message)
        {
            try
            {
                lock (Sync)
                {
                    string directory = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
                    string archive = filePath + ".1";
                    if (File.Exists(filePath) && new FileInfo(filePath).Length > MaxBytes)
                    {
                        try
                        {
                            if (File.Exists(archive)) File.Delete(archive);
                            File.Move(filePath, archive);
                        }
                        catch { }
                    }
                    string line = string.Format("{0} [{1}] {2}{3}",
                        DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"), level, message, Environment.NewLine);
                    File.AppendAllText(filePath, line, Utf8NoBom);
                }
            }
            catch { /* logging must never break battery control */ }
        }

        public static string Tail(string filePath, int maxLines)
        {
            try
            {
                if (!File.Exists(filePath)) return "";
                string[] lines = File.ReadAllLines(filePath, new UTF8Encoding(false));
                if (lines.Length <= maxLines) return string.Join(Environment.NewLine, lines);
                string[] tail = new string[maxLines];
                Array.Copy(lines, lines.Length - maxLines, tail, 0, maxLines);
                return string.Join(Environment.NewLine, tail);
            }
            catch { return ""; }
        }
    }

    public static class StatusStore
    {
        public static void Save(DeviceState state)
        {
            try
            {
                Paths.EnsureDataDir();
                AtomicFile.WriteAllText(Paths.StatusPath, Json.Serialize(state) + Environment.NewLine);
            }
            catch (Exception ex)
            {
                GuardLog.Write("WARN", "写入状态文件失败：" + ex.Message);
            }
        }
    }
}
