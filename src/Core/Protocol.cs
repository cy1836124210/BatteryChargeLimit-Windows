using System;
using System.Collections.Generic;
using System.Management;
using System.Threading;

namespace BatteryChargeLimit.Core
{
    /// <summary>
    /// Xiaomi / Redmi (Bitland MIFS) ACPI-WMI charge-limit protocol.
    /// The 32-byte request layout and the 0x10/0x02 charge-limit command are
    /// documented by the community (XiControl, micontrol) and were re-verified
    /// read/write on a REDMI Book Pro 16 2025 (TM2409).
    /// </summary>
    public static class Protocol
    {
        public const string WmiNamespace = "root\\wmi";
        public const string WmiClass = "MiCommonInterface";
        public const string WmiMethod = "MiInterface";

        public const int BufferSize = 32;
        public const byte OpGet = 0xFA;
        public const byte OpSet = 0xFB;
        public const byte CmdCharge = 0x10;
        public const byte SubLimit = 0x02;
        public const byte SubBatteryHealth = 0x01;
        public const byte CmdPerf = 0x08;

        public const byte StatusOk = 0x80;
        public const byte StatusUnsupported = 0xE0;

        public static readonly int[] SupportedPercents = new int[] { 40, 50, 60, 70, 80, 100 };

        public static bool IsSupportedPercent(int percent)
        {
            for (int i = 0; i < SupportedPercents.Length; i++)
            {
                if (SupportedPercents[i] == percent) return true;
            }
            return false;
        }

        /// <summary>Percent -> firmware threshold code. 100 = no charge limit.</summary>
        public static int PercentToCode(int percent)
        {
            switch (percent)
            {
                case 40: return 0x08;
                case 50: return 0x07;
                case 60: return 0x06;
                case 70: return 0x05;
                case 80: return 0x01; // legacy code used by Xiaomi PC Manager for 80%
                case 100: return 0x00;
                default: throw new ArgumentException("Unsupported charge limit: " + percent);
            }
        }

        /// <summary>Firmware threshold code -> percent, or -1 for an unknown code.</summary>
        public static int CodeToPercent(int code)
        {
            switch (code)
            {
                case 0x00: return 100;
                case 0x01: return 80;
                case 0x04: return 80; // granular duplicate, read-only tolerance
                case 0x05: return 70;
                case 0x06: return 60;
                case 0x07: return 50;
                case 0x08: return 40;
                default: return -1;
            }
        }

        public static string PercentLabel(int percent)
        {
            if (percent == 100) return "不限制";
            if (percent > 0) return percent + "%";
            return "未知";
        }
    }

    public class MiReply
    {
        public bool TransportOk { get; set; }
        public bool Ok { get; set; }
        public byte Status { get; set; }
        public byte Code { get; set; }
        public int Percent { get; set; }
        public byte[] OutData { get; set; }
        public string Error { get; set; }
        public string InstanceName { get; set; }
        public int PerfMode { get; set; }

        public MiReply()
        {
            Percent = -1;
            PerfMode = -1;
            OutData = new byte[0];
            Error = "";
            InstanceName = "";
        }
    }

    /// <summary>
    /// Direct, driver-free access to the Xiaomi firmware interface. Each call opens
    /// a fresh WMI object, so a stale handle can never poison later requests.
    /// </summary>
    public class MiFirmware
    {
        private static readonly object SyncRoot = new object();

        public MiReply GetLimit()
        {
            return InvokeRaw(Protocol.OpGet, Protocol.CmdCharge, Protocol.SubLimit, 0, true);
        }

        /// <summary>Battery state-of-health in percent, or -1 when the model does not expose it.</summary>
        public int GetBatteryHealth()
        {
            MiReply r = InvokeRaw(Protocol.OpGet, Protocol.CmdCharge, Protocol.SubBatteryHealth, 0, false);
            if (!r.TransportOk || r.OutData == null || r.OutData.Length < 7) return -1;
            if (r.OutData[1] != Protocol.StatusOk) return -1;
            if (r.OutData[3] != Protocol.CmdCharge || r.OutData[4] != Protocol.SubBatteryHealth) return -1;
            int health = r.OutData[6];
            if (health < 1 || health > 100) return -1;
            return health;
        }

        /// <summary>
        /// Reads the current firmware performance mode (CMD 0x08). The value lives in
        /// OutData[4]. On TM2409: 0x09 Smart, 0x02 Quiet, 0x03 Fast (100W PD etc.),
        /// 0x04 Beast (140W adapter), 0x0A Eco. Read-only.
        /// </summary>
        public MiReply GetPerfMode()
        {
            return InvokeRawCore(Protocol.OpGet, Protocol.CmdPerf, 0, 0, 2);
        }

        /// <summary>
        /// Reads the charger capability flag from CMD 0x10 sub 0x03:
        /// 0x00 = 140W-or-higher adapter, 0x01 = weaker adapter / no adapter.
        /// Returns -1 when the firmware does not expose this sub-function.
        /// </summary>
        public int GetChargerFlag()
        {
            MiReply r = InvokeRaw(Protocol.OpGet, Protocol.CmdCharge, 0x03, 0, false);
            if (!r.TransportOk || r.OutData == null || r.OutData.Length < 7) return -1;
            if (r.OutData[1] != Protocol.StatusOk) return -1;
            if (r.OutData[3] != Protocol.CmdCharge || r.OutData[4] != 0x03) return -1;
            return r.OutData[6];
        }

        /// <summary>
        /// Switches the firmware performance mode and verifies the result by reading
        /// it back. Retries once if the readback shows the old mode. Unlike the charge
        /// limit, there is no off/on arming sequence; the firmware either accepts the
        /// mode or rejects it (for example Full-Speed on battery power).
        /// </summary>
        public MiReply SetPerfMode(int mode)
        {
            if (!PerfModes.IsSelectable(mode))
            {
                MiReply bad = new MiReply();
                bad.TransportOk = true;
                bad.Error = string.Format("不支持的性能模式：0x{0:X2}（可选：节能 0x0A / 安静 0x02 / 智能 0x09 / 快速 0x03 / 狂暴 0x04）", mode);
                return bad;
            }

            lock (SyncRoot)
            {
                MiReply last = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    // CMD 0x08 takes the mode as the first argument (InData[4]=arg),
                    // unlike the 0x10 charge group where the value is in arg2 (InData[6]).
                    MiReply set = InvokeRawCore(Protocol.OpSet, Protocol.CmdPerf, (byte)mode, 0, 0);
                    if (!set.TransportOk) return MakePerfFailure(set, mode);
                    if (set.OutData == null || set.OutData.Length < 2)
                    {
                        set.Error = "固件返回数据长度异常";
                        return MakePerfFailure(set, mode);
                    }
                    set.Status = set.OutData[1];
                    if (set.Status != Protocol.StatusOk)
                    {
                        set.Error = DescribeStatus("设置性能模式", set.Status);
                        return MakePerfFailure(set, mode);
                    }
                    last = set;

                    Thread.Sleep(220);
                    MiReply check = InvokeRawCore(Protocol.OpGet, Protocol.CmdPerf, 0, 0, 2);
                    if (check.Ok && check.PerfMode == mode) return check;
                    if (!check.TransportOk) return MakePerfFailure(check, mode);
                    last = check;

                    if (attempt == 0) Thread.Sleep(200);
                }
                return MakePerfFailure(last, mode);
            }
        }

        private MiReply MakePerfFailure(MiReply last, int targetMode)
        {
            MiReply fail = new MiReply();
            fail.TransportOk = last != null ? last.TransportOk : true;
            fail.Status = last != null ? last.Status : (byte)0;
            fail.PerfMode = last != null ? last.PerfMode : -1;
            fail.OutData = last != null ? last.OutData : new byte[0];
            fail.InstanceName = last != null ? last.InstanceName : "";

            string detail;
            if (last != null && !string.IsNullOrEmpty(last.Error)) detail = last.Error;
            else if (last != null && last.Ok)
                detail = string.Format("写入后固件回读为 {0}（0x{1:X2}），与目标 {2}（0x{3:X2}）不一致；该档位可能需要插电或更高功率的适配器",
                    PerfModes.Label(last.PerfMode), last.PerfMode, PerfModes.Label(targetMode), targetMode);
            else detail = "写入后未能确认结果";
            fail.Error = string.Format("切换性能模式为 {0} 失败：{1}", PerfModes.Label(targetMode), detail);
            return fail;
        }

        /// <summary>
        /// Apply a charge limit and verify it by reading the threshold back from the
        /// firmware. 100 disables the limit.
        ///
        /// Primary sequence (the one used by the original Linux tool and verified
        /// on TM2409): SET 0xFB code, then GET 0xFA twice, then read back.
        /// Fallback for firmware that wants an explicit off -> on transition:
        /// SET 0, SET code, read back. The fallback is only attempted after a clear
        /// rejection or a valid contradicting readback, never after a transport error.
        /// </summary>
        public MiReply Apply(int percent)
        {
            if (!Protocol.IsSupportedPercent(percent))
            {
                MiReply bad = new MiReply();
                bad.TransportOk = true;
                bad.Error = "不支持的充电上限：" + percent + "%（可选 40 / 50 / 60 / 70 / 80 / 100）";
                return bad;
            }

            lock (SyncRoot)
            {
                if (percent == 100) return DisableLocked();

                int target = Protocol.PercentToCode(percent);
                MiReply last = null;

                // --- Primary sequence -------------------------------------------------
                MiReply set = SetCodeLocked((byte)target);
                last = set;
                if (set.TransportOk && set.Ok)
                {
                    Thread.Sleep(150);
                    InvokeRaw(Protocol.OpGet, Protocol.CmdCharge, Protocol.SubLimit, 0, false); // enable #1
                    Thread.Sleep(80);
                    InvokeRaw(Protocol.OpGet, Protocol.CmdCharge, Protocol.SubLimit, 0, false); // enable #2
                    Thread.Sleep(150);

                    MiReply check = GetLimit();
                    if (check.Ok && check.Percent == percent) return check;
                    if (!check.TransportOk) return MakeFailure(check, percent);
                    last = check;

                    // A valid reply came back but the firmware holds another level.
                    // This is the cue for the off -> on fallback (TM2424-style firmware).
                }
                else if (!set.TransportOk)
                {
                    return MakeFailure(set, percent);
                }
                else if (set.Status == Protocol.StatusUnsupported)
                {
                    // The firmware says this command does not exist; retrying another
                    // sequence would only be guesswork.
                    return MakeFailure(set, percent);
                }

                // --- Fallback: explicit off -> on ------------------------------------
                MiReply off = SetCodeLocked(0x00);
                if (!off.TransportOk) return MakeFailure(off, percent);
                if (off.Ok)
                {
                    Thread.Sleep(150);
                    MiReply on = SetCodeLocked((byte)target);
                    if (!on.TransportOk) return MakeFailure(on, percent);
                    last = on;
                    if (on.Ok)
                    {
                        Thread.Sleep(200);
                        MiReply check2 = GetLimit();
                        if (check2.Ok && check2.Percent == percent) return check2;
                        last = check2;
                    }
                }

                return MakeFailure(last, percent);
            }
        }

        private MiReply DisableLocked()
        {
            MiReply last = null;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                MiReply set = SetCodeLocked(0x00);
                if (!set.TransportOk) return MakeFailure(set, 100);
                last = set;
                if (!set.Ok) continue;

                Thread.Sleep(150);
                MiReply check = GetLimit();
                if (check.Ok && check.Percent == 100) return check;
                if (!check.TransportOk) return MakeFailure(check, 100);
                last = check;
            }

            return MakeFailure(last, 100);
        }

        private MiReply SetCodeLocked(byte code)
        {
            MiReply r = InvokeRaw(Protocol.OpSet, Protocol.CmdCharge, Protocol.SubLimit, code, false);
            if (!r.TransportOk) return r;
            if (r.OutData == null || r.OutData.Length < 7)
            {
                r.Error = "固件返回数据长度异常（期望至少 7 字节）";
                return r;
            }

            r.Status = r.OutData[1];
            if (r.Status == Protocol.StatusOk)
            {
                r.Ok = true;
                r.Error = "";
            }
            else
            {
                r.Ok = false;
                r.Error = DescribeStatus("写入", r.Status);
            }
            return r;
        }

        private MiReply MakeFailure(MiReply last, int percent)
        {
            MiReply fail = new MiReply();
            fail.TransportOk = last != null ? last.TransportOk : true;
            fail.Status = last != null ? last.Status : (byte)0;
            fail.Code = last != null ? last.Code : (byte)0;
            fail.Percent = last != null ? last.Percent : -1;
            fail.OutData = last != null ? last.OutData : new byte[0];
            fail.InstanceName = last != null ? last.InstanceName : "";

            string detail = "写入后未能确认结果";
            if (last != null)
            {
                if (!string.IsNullOrEmpty(last.Error)) detail = last.Error;
                else if (last.Ok && last.Percent >= 0)
                    detail = string.Format("写入后固件回读为 {0}，与目标 {1} 不一致", Protocol.PercentLabel(last.Percent), Protocol.PercentLabel(percent));
            }

            fail.Error = string.Format("设置充电上限为 {0} 失败：{1}", Protocol.PercentLabel(percent), detail);
            return fail;
        }

        private static string DescribeStatus(string action, byte status)
        {
            if (status == Protocol.StatusUnsupported) return "当前固件不支持该充电阈值功能（状态 0xE0）";
            if (status == 0x00) return action + "请求被固件拒绝（状态 0x00）";
            return string.Format("{0}请求返回异常状态 0x{1:X2}", action, status);
        }

        private MiReply InvokeRaw(byte op, byte cmd, byte sub, byte arg2, bool parseLimit)
        {
            return InvokeRawCore(op, cmd, sub, arg2, parseLimit ? 1 : 0);
        }

        private MiReply InvokeRawCore(byte op, byte cmd, byte sub, byte arg2, int parseKind)
        {
            MiReply reply = new MiReply();
            try
            {
                byte[] request = new byte[Protocol.BufferSize];
                request[1] = op;
                request[3] = cmd;
                request[4] = sub;
                request[6] = arg2;

                ManagementObject chosen = null;
                int bestScore = -1;
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(Protocol.WmiNamespace, "SELECT * FROM " + Protocol.WmiClass))
                {
                    ManagementObjectCollection results = searcher.Get();
                    foreach (ManagementObject mo in results)
                    {
                        string instance = GetString(mo, "InstanceName");
                        bool active = true;
                        try
                        {
                            object activeObj = mo["Active"];
                            if (activeObj is bool) active = (bool)activeObj;
                        }
                        catch { }

                        // Prefer the firmware service instance (MIFS) and an active one.
                        bool looksLikeFirmware = instance.IndexOf("MIFS", StringComparison.OrdinalIgnoreCase) >= 0;
                        int score = (looksLikeFirmware ? 2 : 0) + (active ? 1 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            chosen = mo;
                        }
                        if (score == 3) break;
                    }
                }

                if (chosen == null)
                {
                    reply.Error = "未找到小米固件接口 " + Protocol.WmiClass + "（此机型或固件可能不支持充电阈值）";
                    return reply;
                }

                using (chosen)
                {
                    reply.InstanceName = GetString(chosen, "InstanceName");
                    using (ManagementBaseObject inParams = chosen.GetMethodParameters(Protocol.WmiMethod))
                    {
                        inParams["InData"] = request;
                        using (ManagementBaseObject outParams = chosen.InvokeMethod(Protocol.WmiMethod, inParams, null))
                        {
                            if (outParams == null)
                            {
                                reply.Error = "固件接口没有返回结果";
                                return reply;
                            }

                            // This vendor method has no "ReturnValue" out-property when invoked
                            // through System.Management (only CIM surfaces one). Success is
                            // determined by ReturnCode == 0 plus the status byte in OutData.
                            object returnValue = null;
                            try { returnValue = outParams["ReturnValue"]; } catch { returnValue = null; }
                            object returnCodeObj = null;
                            try { returnCodeObj = outParams["ReturnCode"]; } catch { returnCodeObj = null; }
                            int returnCode = 0;
                            if (returnCodeObj != null)
                            {
                                try { returnCode = Convert.ToInt32(returnCodeObj); } catch { returnCode = -1; }
                            }

                            reply.OutData = NormalizeBytes(outParams["OutData"]);
                            reply.TransportOk = true;

                            bool methodOk = !(returnValue is bool) || (bool)returnValue;
                            if (!methodOk || (returnCodeObj != null && returnCode != 0))
                            {
                                reply.Error = string.Format("固件调用失败（ReturnCode={0}）", returnCode);
                                reply.TransportOk = false;
                                return reply;
                            }
                        }
                    }
                }

                if (parseKind == 1) ParseLimitReply(reply);
                else if (parseKind == 2) ParsePerfReply(reply);
            }
            catch (ManagementException ex)
            {
                reply.Error = DescribeManagementException(ex);
            }
            catch (UnauthorizedAccessException)
            {
                reply.Error = "访问固件接口被拒绝（需要管理员权限）";
            }
            catch (Exception ex)
            {
                reply.Error = "访问固件接口失败：" + ex.Message;
            }
            return reply;
        }

        private static void ParsePerfReply(MiReply reply)
        {
            if (!reply.TransportOk) return;
            byte[] d = reply.OutData;
            if (d == null || d.Length < 5)
            {
                reply.Error = "固件返回数据长度异常（期望至少 5 字节）";
                return;
            }
            reply.Status = d[1];
            if (d[3] != Protocol.CmdPerf)
            {
                reply.Error = string.Format("固件响应与请求不匹配（返回 cmd=0x{0:X2}）", d[3]);
                return;
            }
            if (reply.Status != Protocol.StatusOk)
            {
                reply.Error = DescribeStatus("读取性能模式", reply.Status);
                return;
            }
            reply.PerfMode = d[4];
            reply.Ok = true;
            reply.Error = "";
        }

        private static void ParseLimitReply(MiReply reply)
        {
            if (!reply.TransportOk) return;
            byte[] d = reply.OutData;
            if (d == null || d.Length < 7)
            {
                reply.Error = "固件返回数据长度异常（期望至少 7 字节）";
                return;
            }

            reply.Status = d[1];
            if (d[3] != Protocol.CmdCharge || d[4] != Protocol.SubLimit)
            {
                reply.Error = string.Format("固件响应与请求不匹配（返回 cmd=0x{0:X2}, sub=0x{1:X2}）", d[3], d[4]);
                return;
            }
            if (reply.Status != Protocol.StatusOk)
            {
                reply.Error = DescribeStatus("读取", reply.Status);
                return;
            }

            reply.Code = d[6];
            int percent = Protocol.CodeToPercent(reply.Code);
            if (percent < 0)
            {
                reply.Error = string.Format("固件返回了未识别的阈值代码 0x{0:X2}", reply.Code);
                return;
            }

            reply.Percent = percent;
            reply.Ok = true;
            reply.Error = "";
        }

        private static string DescribeManagementException(ManagementException ex)
        {
            string msg = ex.Message ?? "";
            if (ex.ErrorCode == ManagementStatus.AccessDenied ||
                msg.IndexOf("Access denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("拒绝访问", StringComparison.Ordinal) >= 0)
            {
                return "访问固件接口被拒绝（需要管理员权限）";
            }
            if (ex.ErrorCode == ManagementStatus.InvalidNamespace ||
                msg.IndexOf("Invalid namespace", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "系统未提供 WMI 命名空间 root\\wmi";
            }
            return "WMI 调用失败：" + msg;
        }

        private static string GetString(ManagementObject mo, string property)
        {
            try
            {
                object v = mo[property];
                return v == null ? "" : v.ToString();
            }
            catch { return ""; }
        }

        private static byte[] NormalizeBytes(object value)
        {
            byte[] bytes = value as byte[];
            if (bytes != null) return bytes;
            Array array = value as Array;
            if (array == null) return new byte[0];
            byte[] result = new byte[array.Length];
            for (int i = 0; i < array.Length; i++)
            {
                try { result[i] = Convert.ToByte(array.GetValue(i)); } catch { result[i] = 0; }
            }
            return result;
        }
    }
}
