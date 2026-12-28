using System;
using System.Collections.Generic;
using System.Text;
using BatteryChargeLimit.Core;

namespace BatteryChargeLimit.Cli
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                if (Console.IsOutputRedirected || Console.IsErrorRedirected)
                {
                    Console.OutputEncoding = new UTF8Encoding(false);
                }
            }
            catch { }

            if (args == null || args.Length == 0) { PrintHelp(); return 0; }

            string command = (args[0] ?? "").Trim().ToLowerInvariant();
            if (command == "help" || command == "-h" || command == "--help" || command == "/?") { PrintHelp(); return 0; }
            if (command == "version" || command == "--version" || command == "-v")
            {
                Console.WriteLine(AppInfo.EnglishName + " " + AppInfo.Version);
                return 0;
            }

            int limit;
            if (TryParseLimitToken(command, out limit)) return DoSet(limit);

            if (command == "set" || command == "limit")
            {
                if (args.Length < 2)
                {
                    WriteError("用法：bcl set 80（可选 40 / 50 / 60 / 70 / 80 / 100）");
                    return 2;
                }
                if (!TryParseLimitValue(args[1], out limit))
                {
                    WriteError("不支持的上限：" + args[1] + "（可选 40 / 50 / 60 / 70 / 80 / 100 / disable）");
                    return 2;
                }
                return DoSet(limit);
            }

            switch (command)
            {
                case "status":
                    return DoStatus();
                case "test":
                case "selftest":
                case "verify":
                    return DoSelfTest();
                case "reapply":
                    return DoReapply();
                case "auto":
                case "guard":
                    return DoAuto(args);
                case "perf":
                case "mode":
                case "performance":
                    return DoPerf(args);
                default:
                    WriteError("未知命令：" + args[0] + "。运行 bcl help 查看用法。");
                    return 2;
            }
        }

        private static bool TryParseLimitToken(string token, out int limit)
        {
            limit = 0;
            if (token == "disable" || token == "off") { limit = 100; return true; }
            return TryParseLimitValue(token, out limit);
        }

        private static bool TryParseLimitValue(string token, out int limit)
        {
            limit = 0;
            if (token == "disable" || token == "off") { limit = 100; return true; }
            int parsed;
            if (!int.TryParse(token, out parsed)) return false;
            if (!Protocol.IsSupportedPercent(parsed)) return false;
            limit = parsed;
            return true;
        }

        private static string ConnectingError(PipeResponse response)
        {
            string msg = "无法连接后台守护服务。请先运行安装脚本 install.cmd 安装并启动服务。";
            if (response != null && !string.IsNullOrEmpty(response.Error)) msg += Environment.NewLine + "详情：" + response.Error;
            return msg;
        }

        private static int DoStatus()
        {
            bool connected;
            PipeResponse response = ServiceClient.Status(out connected);
            if (!connected || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }
            if (response.State == null)
            {
                WriteError(string.IsNullOrEmpty(response.Error) ? "后台服务没有返回状态。" : response.Error);
                return 1;
            }
            PrintState(response.State);
            return 0;
        }

        private static int DoSet(int limit)
        {
            bool connected;
            PipeResponse response = ServiceClient.SetLimit(limit, out connected);
            if (!connected || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }

            if (response.Ok && response.State != null)
            {
                if (limit == 100)
                {
                    Console.WriteLine("已关闭充电上限：可以充满到 100%（固件回读：不限制）");
                }
                else
                {
                    string readback = response.State.FirmwareOk
                        ? "固件回读：" + response.State.ActualPercent + "%"
                        : "固件回读：失败";
                    Console.WriteLine(string.Format("已开启充电上限：{0}%（{1}）", limit, readback));
                }
                if (response.State.AutoApply)
                {
                    Console.WriteLine("后台守护已开启：开机、唤醒或电源切换后会自动恢复该设置。");
                }
                else
                {
                    Console.WriteLine("提示：自动重新应用当前已暂停（bcl auto on 可开启）。");
                }
                return 0;
            }

            WriteError(string.IsNullOrEmpty(response.Error) ? "设置充电上限失败。" : response.Error);
            if (response.State != null) PrintState(response.State);
            return 1;
        }

        private static int DoReapply()
        {
            bool connected;
            PipeResponse response = ServiceClient.Reapply(out connected);
            if (!connected || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }
            if (response.Ok)
            {
                Console.WriteLine("已重新应用设定值" + (response.State != null ? "：" + Protocol.PercentLabel(response.State.DesiredPercent) : ""));
                return 0;
            }
            WriteError(string.IsNullOrEmpty(response.Error) ? "重新应用失败。" : response.Error);
            return 1;
        }

        private static int DoAuto(string[] args)
        {
            if (args.Length < 2)
            {
                bool connected;
                PipeResponse status = ServiceClient.Status(out connected);
                if (!connected || status == null || status.State == null)
                {
                    WriteError(ConnectingError(status));
                    return 1;
                }
                Console.WriteLine("自动重新应用：" + (status.State.AutoApply ? "已启用" : "已暂停"));
                return 0;
            }
            string value = (args[1] ?? "").Trim().ToLowerInvariant();
            bool enable;
            if (value == "on" || value == "1" || value == "true" || value == "enable") enable = true;
            else if (value == "off" || value == "0" || value == "false" || value == "disable") enable = false;
            else
            {
                WriteError("用法：bcl auto on|off");
                return 2;
            }

            bool conn;
            PipeResponse response = ServiceClient.SetAutoApply(enable, out conn);
            if (!conn || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }
            if (response.Ok)
            {
                Console.WriteLine("自动重新应用：" + (enable ? "已启用" : "已暂停"));
                return 0;
            }
            WriteError(string.IsNullOrEmpty(response.Error) ? "修改自动应用状态失败。" : response.Error);
            return 1;
        }

        private static int DoPerf(string[] args)
        {
            if (args.Length < 2 || args[1] == "get" || args[1] == "status")
            {
                bool connected;
                PipeResponse status = ServiceClient.Status(out connected);
                if (!connected || status == null || status.State == null)
                {
                    WriteError(ConnectingError(status));
                    return 1;
                }
                if (status.State.PerfOk)
                {
                    Console.WriteLine(string.Format("性能模式：{0}（代码 0x{1:X2}）", PerfModes.Label(status.State.PerfMode), status.State.PerfMode));
                    return 0;
                }
                WriteError("无法读取性能模式：" + status.State.PerfError);
                return 1;
            }

            int mode;
            if (!TryParsePerfMode(args[1], out mode))
            {
                WriteError("不支持的性能模式：" + args[1] + "（可选：eco / quiet / smart / fast / beast；其中 fast 对应非 140W 适配器，beast 需要 140W 适配器与插电）");
                return 2;
            }

            bool conn;
            PipeResponse response = ServiceClient.SetPerfMode(mode, out conn);
            if (!conn || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }
            if (response.Ok)
            {
                string readback = response.State != null && response.State.PerfOk
                    ? string.Format("固件回读：{0}（0x{1:X2}）", PerfModes.Label(response.State.PerfMode), response.State.PerfMode)
                    : "固件回读：成功";
                Console.WriteLine(string.Format("已切换性能模式：{0}（{1}）", PerfModes.Label(mode), readback));
                return 0;
            }
            WriteError(string.IsNullOrEmpty(response.Error) ? "切换性能模式失败。" : response.Error);
            return 1;
        }

        private static bool TryParsePerfMode(string token, out int mode)
        {
            mode = 0;
            string value = (token ?? "").Trim().ToLowerInvariant();
            switch (value)
            {
                case "eco":
                case "saver":
                case "节能":
                case "10":
                    mode = PerfModes.Eco; return true;
                case "quiet":
                case "silent":
                case "安静":
                case "2":
                    mode = PerfModes.Quiet; return true;
                case "smart":
                case "auto":
                case "intelligent":
                case "智能":
                case "9":
                    mode = PerfModes.Smart; return true;
                case "fast":
                case "quick":
                case "turbo":
                case "performance":
                case "快速":
                case "快速模式":
                case "极速":
                case "3":
                    mode = PerfModes.Fast; return true;
                case "beast":
                case "full":
                case "fullspeed":
                case "full-speed":
                case "extreme":
                case "狂暴":
                case "狂暴模式":
                case "全速":
                case "4":
                    mode = PerfModes.Beast; return true;
                default:
                    // Accept hexadecimal codes such as 0x09 as well.
                    try
                    {
                        int parsed = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                            ? Convert.ToInt32(value.Substring(2), 16)
                            : -1;
                        if (parsed >= 0 && PerfModes.IsSelectable(parsed))
                        {
                            mode = parsed;
                            return true;
                        }
                    }
                    catch { }
                    return false;
            }
        }

        private static int DoSelfTest()
        {
            bool connected;
            PipeResponse response = ServiceClient.SelfTest(out connected);
            if (!connected || response == null)
            {
                WriteError(ConnectingError(response));
                return 1;
            }
            if (response.Checks == null)
            {
                WriteError(string.IsNullOrEmpty(response.Error) ? "后台服务没有返回诊断结果。" : response.Error);
                return 1;
            }

            Console.WriteLine("== 电池充电上限自检（只读）==");
            int fails = 0;
            foreach (CheckItem check in response.Checks)
            {
                string tag = "[ OK ]";
                ConsoleColor color = ConsoleColor.Green;
                if (check.Status == "warn") { tag = "[WARN]"; color = ConsoleColor.Yellow; }
                else if (check.Status == "fail") { tag = "[FAIL]"; color = ConsoleColor.Red; fails++; }
                WriteTag(tag, color);
                Console.WriteLine(" " + check.Name + "：" + check.Detail);
            }
            if (fails == 0)
            {
                Console.WriteLine("== 自检通过（0 项失败）==");
                return 0;
            }
            Console.WriteLine("== 自检失败：" + fails + " 项 ==");
            return 1;
        }

        private static void PrintState(DeviceState s)
        {
            Console.WriteLine(AppInfo.ProductName + "（" + AppInfo.EnglishName + " v" + AppInfo.Version + "）");
            Console.WriteLine("  设定上限：" + Protocol.PercentLabel(s.DesiredPercent) + "（自动应用：" + (s.AutoApply ? "已启用" : "已暂停") + "）");
            if (s.FirmwareOk)
            {
                Console.WriteLine(string.Format("  固件回读：{0}（代码 0x{1:X2}，状态 0x{2:X2}）",
                    Protocol.PercentLabel(s.ActualPercent), s.ActualCode, s.FirmwareStatus));
            }
            else
            {
                Console.WriteLine("  固件回读：失败 — " + s.FirmwareError);
            }
            if (s.PerfOk)
            {
                string adapter = !s.PowerOnline ? "未接通电源" : (s.Charger140 ? "140W 适配器（狂暴模式可用）" : "非 140W 适配器（快速模式可用）");
                Console.WriteLine(string.Format("  性能模式：{0}（代码 0x{1:X2}）· {2}", PerfModes.Label(s.PerfMode), s.PerfMode, adapter));
            }
            else
            {
                Console.WriteLine("  性能模式：读取失败 — " + s.PerfError);
            }
            string battery = s.BatteryPercent >= 0 ? s.BatteryPercent + "%" : "未知";
            Console.WriteLine("  当前电量：" + battery + " · " + DescribePower(s));
            if (s.BatteryHealthPercent > 0) Console.WriteLine("  电池健康：" + s.BatteryHealthPercent + "%");
            Console.WriteLine("  守护服务：v" + s.ServiceVersion + " · " + (string.IsNullOrEmpty(s.ServiceAccount) ? "SYSTEM" : s.ServiceAccount));
            if (!string.IsNullOrEmpty(s.SettingsError)) Console.WriteLine("  配置提示：" + s.SettingsError);
            if (s.LastApplyUtc > 0)
            {
                Console.WriteLine("  最近应用：" + TimeUtil.FormatLocal(s.LastApplyUtc) + " · " + s.LastApplyMessage);
            }
        }

        internal static string DescribePower(DeviceState s)
        {
            if (s.PowerOnline && s.Charging) return "已接通电源，正在充电";
            if (s.PowerOnline && !s.Charging)
            {
                if (s.FirmwareOk && s.ActualPercent > 0 && s.ActualPercent < 100) return "已接通电源，已停止充电（达到上限）";
                return "已接通电源，未充电";
            }
            if (s.Discharging) return "正在使用电池";
            return "电源状态未知";
        }

        private static void WriteTag(string tag, ConsoleColor color)
        {
            ConsoleColor previous = Console.ForegroundColor;
            try
            {
                Console.ForegroundColor = color;
                Console.Write(tag);
            }
            finally
            {
                Console.ForegroundColor = previous;
            }
        }

        private static void WriteError(string message)
        {
            Console.Error.WriteLine("错误：" + message);
        }

        private static void PrintHelp()
        {
            Console.WriteLine(AppInfo.ProductName + " · " + AppInfo.EnglishName + " v" + AppInfo.Version);
            Console.WriteLine();
            Console.WriteLine("用法：");
            Console.WriteLine("  bcl 80           限制充电到 80%（可选 40 / 50 / 60 / 70 / 80）");
            Console.WriteLine("  bcl 100          取消限制，允许充满到 100%（也可用 bcl disable）");
            Console.WriteLine("  bcl status       查看设定、固件回读、电量与守护状态");
            Console.WriteLine("  bcl set 70       显式设置充电上限");
            Console.WriteLine("  bcl auto on|off  开启或暂停自动重新应用（后台服务需已安装）");
            Console.WriteLine("  bcl auto         查看自动重新应用状态");
            Console.WriteLine("  bcl perf         查看当前固件性能模式与适配器能力");
            Console.WriteLine("  bcl perf fast    切换性能模式：eco / quiet / smart / fast / beast");
            Console.WriteLine("                   fast 用于 100W PD 等非 140W 适配器；beast 需要 140W 适配器；均需插电");
            Console.WriteLine("  bcl reapply      立即按已保存的设定值重新应用");
            Console.WriteLine("  bcl test         自检（只读，不改变充电上限）");
            Console.WriteLine("  bcl version      显示版本");
            Console.WriteLine();
            Console.WriteLine("命令通过本机守护服务执行，普通终端即可运行，无需管理员权限。");
            Console.WriteLine("若提示无法连接服务，请先运行 install.cmd 安装；图形界面可使用桌面上的“电池充电上限”。");
        }
    }
}
