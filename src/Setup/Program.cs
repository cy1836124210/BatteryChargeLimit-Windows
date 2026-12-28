using System;
using System.Threading;
using System.Windows.Forms;
using BatteryChargeLimit.Core;

namespace BatteryChargeLimit.Setup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool uninstall = HasFlag(args, "--uninstall");
            bool silent = HasFlag(args, "--silent") || HasFlag(args, "/S") || HasFlag(args, "--quiet");
            try
            {
                if (silent)
                {
                    string requestedDir;
                    TryGetOption(args, "--dir", out requestedDir);
                    string error;
                    bool ok;
                    if (uninstall) ok = SetupEngine.Uninstall(HasFlag(args, "--purge"), requestedDir, null, out error);
                    else ok = SetupEngine.Install(true, true, requestedDir, null, out error);
                    return ok ? 0 : 1;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnThreadException;
                using (SetupForm form = new SetupForm(uninstall))
                {
                    Application.Run(form);
                    return form.ExitCode;
                }
            }
            catch (Exception ex)
            {
                try { SetupEngine.Log("ERROR", "安装程序异常：" + ex); } catch { }
                if (!silent)
                {
                    try { MessageBox.Show("安装程序遇到错误：" + ex.Message, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
                }
                return 1;
            }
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
            try { SetupEngine.Log("ERROR", "安装界面未处理异常：" + (e.Exception == null ? "unknown" : e.Exception.ToString())); } catch { }
        }
    }
}
