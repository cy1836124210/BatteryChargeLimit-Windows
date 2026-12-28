using System;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using BatteryChargeLimit.Core;

namespace BatteryChargeLimit.Gui
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (HasFlag(args, "--service"))
            {
                ServiceBase.Run(new BatteryChargeLimitService());
                return 0;
            }

            if (HasFlag(args, "--install-service"))
            {
                int limit;
                bool limitProvided = TryGetLimit(args, out limit);
                string targetDir;
                TryGetOption(args, "--dir", out targetDir);
                string error;
                bool ok = BatteryChargeLimit.Core.ServiceInstaller.InstallAndStart(limitProvided, limit, targetDir, out error);
                return ok ? 0 : 1;
            }

            if (HasFlag(args, "--uninstall-service"))
            {
                string error;
                return BatteryChargeLimit.Core.ServiceInstaller.Uninstall(out error) ? 0 : 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            using (MainForm form = new MainForm())
            {
                Application.Run(form);
            }
            return 0;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool TryGetLimit(string[] args, out int limit)
        {
            limit = 0;
            if (args == null) return false;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--limit", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(args[i + 1], out limit);
                    return true;
                }
            }
            return false;
        }

        private static bool TryGetOption(string[] args, string option, out string value)
        {
            value = null;
            if (args == null) return false;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase))
                {
                    value = args[i + 1];
                    return true;
                }
            }
            return false;
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            ReportFatal(e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            ReportFatal(e.ExceptionObject as Exception);
        }

        private static void ReportFatal(Exception ex)
        {
            try
            {
                GuardLog.Write("ERROR", "界面未处理异常：" + (ex == null ? "unknown" : ex.ToString()));
            }
            catch { }
            try
            {
                MessageBox.Show(
                    "界面遇到未处理的错误：" + (ex == null ? "未知错误" : ex.Message) +
                    "\r\n\r\n后台守护服务不受影响；重新打开界面即可。" +
                    "\r\n日志目录：" + Paths.DataDir,
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
