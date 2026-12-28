using System;
using System.Collections.Generic;

namespace BatteryChargeLimit.Core
{
    /// <summary>
    /// Firmware performance / thermal modes exposed by MIFS CMD 0x08. On TM2409
    /// (REDMI Book Pro 16 2025) these are discrete presets, not arbitrary TDP values.
    /// </summary>
    public static class PerfModes
    {
        public const int Balance = 0x01;   // accepted by some Bitland models; ignored on TM2409
        public const int Quiet = 0x02;
        public const int Fast = 0x03;      // 快速模式: 100W PD and other non-140W adapters
        public const int Beast = 0x04;     // 狂暴模式: requires a 140W adapter
        public const int Turbo = 0x03;     // alias used by some tools
        public const int FullSpeed = 0x04; // alias used by some tools
        public const int Smart = 0x09;
        public const int Eco = 0x0A;

        /// <summary>Display order from the most power-saving to the highest performance.</summary>
        public static readonly int[] DisplayOrder = new int[] { Eco, Quiet, Smart, Fast, Beast };

        public static bool IsSelectable(int mode)
        {
            return mode == Eco || mode == Quiet || mode == Smart || mode == Fast || mode == Beast;
        }

        public static string Label(int mode)
        {
            switch (mode)
            {
                case Balance: return "均衡";
                case Quiet: return "安静模式";
                case Fast: return "快速模式";
                case Beast: return "狂暴模式";
                case Smart: return "智能模式";
                case Eco: return "节能模式";
                default: return string.Format("未知（0x{0:X2}）", mode);
            }
        }

        public static string EnglishName(int mode)
        {
            switch (mode)
            {
                case Balance: return "balance";
                case Quiet: return "quiet";
                case Fast: return "fast";
                case Beast: return "beast";
                case Smart: return "smart";
                case Eco: return "eco";
                default: return "unknown";
            }
        }

        public static string Description(int mode)
        {
            switch (mode)
            {
                case Eco: return "优先续航，降低性能释放，适合外出使用";
                case Quiet: return "更低噪音的风扇策略，适合会议或阅读";
                case Smart: return "固件自动平衡性能与噪音（默认）";
                case Fast: return "适合 100W PD 等非 140W 适配器";
                case Beast: return "需 140W 适配器，性能释放最高";
                case Balance: return "部分机型可用（本机型通常会忽略此档）";
                default: return "";
            }
        }
    }

    public class AppSettings
    {
        public int LimitPercent { get; set; }
        public bool AutoApply { get; set; }

        public AppSettings()
        {
            LimitPercent = 80;
            AutoApply = true;
        }

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.LimitPercent = LimitPercent;
            copy.AutoApply = AutoApply;
            return copy;
        }
    }

    public class BatterySnapshot
    {
        public int Percent { get; set; }
        public string Name { get; set; }
        public bool PowerOnline { get; set; }
        public bool Charging { get; set; }
        public bool Discharging { get; set; }
        public int ChargeRateMw { get; set; }
        public int DischargeRateMw { get; set; }
        public int VoltageMv { get; set; }
        public int RemainingCapacity { get; set; }
        public string Error { get; set; }

        public BatterySnapshot()
        {
            Percent = -1;
            Name = "";
            Error = "";
        }
    }

    public class DeviceState
    {
        public bool ServiceRunning { get; set; }
        public string ServiceVersion { get; set; }
        public string ServiceAccount { get; set; }
        public long ServiceStartedUtc { get; set; }
        public string Model { get; set; }
        public string BiosVersion { get; set; }
        public long TimestampUtc { get; set; }

        public int DesiredPercent { get; set; }
        public bool AutoApply { get; set; }
        public string SettingsError { get; set; }

        public bool FirmwareOk { get; set; }
        public string FirmwareError { get; set; }
        public int ActualPercent { get; set; }
        public int ActualCode { get; set; }
        public int FirmwareStatus { get; set; }
        public string FirmwareInstance { get; set; }

        public int BatteryPercent { get; set; }
        public string BatteryName { get; set; }
        public bool PowerOnline { get; set; }
        public bool Charging { get; set; }
        public bool Discharging { get; set; }
        public int ChargeRateMw { get; set; }
        public int DischargeRateMw { get; set; }
        public int VoltageMv { get; set; }
        public int RemainingCapacity { get; set; }
        public int BatteryHealthPercent { get; set; }
        public string BatteryError { get; set; }

        public bool PerfOk { get; set; }
        public int PerfMode { get; set; }
        public int PerfStatus { get; set; }
        public string PerfError { get; set; }
        public int ChargerFlag { get; set; }
        public bool Charger140 { get; set; }

        public long LastApplyUtc { get; set; }
        public bool LastApplyOk { get; set; }
        public string LastApplyMessage { get; set; }

        public DeviceState()
        {
            ServiceVersion = "";
            ServiceAccount = "";
            Model = "";
            BiosVersion = "";
            SettingsError = "";
            FirmwareError = "";
            FirmwareInstance = "";
            BatteryName = "";
            BatteryError = "";
            LastApplyMessage = "";
            LastApplyOk = true;
            ActualPercent = -1;
            ActualCode = -1;
            FirmwareStatus = -1;
            BatteryPercent = -1;
            BatteryHealthPercent = -1;
            PerfMode = -1;
            PerfStatus = -1;
            PerfError = "";
            ChargerFlag = -1;
            DesiredPercent = 80;
        }
    }

    public class CheckItem
    {
        public string Name { get; set; }
        public string Status { get; set; } // ok | warn | fail
        public string Detail { get; set; }

        public CheckItem()
        {
            Name = "";
            Status = "ok";
            Detail = "";
        }

        public CheckItem(string name, string status, string detail)
        {
            Name = name;
            Status = status;
            Detail = detail;
        }
    }

    public class PipeRequest
    {
        public string Cmd { get; set; }
        public int Limit { get; set; }
        public bool Enabled { get; set; }
        public int Mode { get; set; }

        public PipeRequest()
        {
            Cmd = "";
        }
    }

    public class PipeResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public DeviceState State { get; set; }
        public CheckItem[] Checks { get; set; }

        public PipeResponse()
        {
            Error = "";
            Checks = new CheckItem[0];
        }
    }
}
