using System;
using System.Collections.Generic;
using System.Management;

namespace BatteryChargeLimit.Core
{
    /// <summary>Reads live battery telemetry through standard Windows battery WMI classes.</summary>
    public static class BatteryReader
    {
        public static BatterySnapshot Read()
        {
            BatterySnapshot snapshot = new BatterySnapshot();
            List<string> errors = new List<string>();

            int win32Percent = -1;
            int win32Status = -1;
            string batteryName = "";
            bool haveWin32 = false;

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\CIMV2", "SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery"))
                {
                    ManagementObjectCollection results = searcher.Get();
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            batteryName = GetString(mo, "Name");
                            win32Percent = GetInt(mo, "EstimatedChargeRemaining", -1);
                            win32Status = GetInt(mo, "BatteryStatus", -1);
                            haveWin32 = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add("Win32_Battery: " + ex.Message);
            }

            snapshot.Name = batteryName;
            snapshot.Percent = win32Percent;

            bool haveStatus = false;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT PowerOnline, Charging, Discharging, ChargeRate, DischargeRate, Voltage, RemainingCapacity FROM BatteryStatus"))
                {
                    ManagementObjectCollection results = searcher.Get();
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            snapshot.PowerOnline = GetBool(mo, "PowerOnline");
                            snapshot.Charging = GetBool(mo, "Charging");
                            snapshot.Discharging = GetBool(mo, "Discharging");
                            snapshot.ChargeRateMw = GetInt(mo, "ChargeRate", 0);
                            snapshot.DischargeRateMw = GetInt(mo, "DischargeRate", 0);
                            snapshot.VoltageMv = GetInt(mo, "Voltage", 0);
                            snapshot.RemainingCapacity = GetInt(mo, "RemainingCapacity", 0);
                            haveStatus = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add("BatteryStatus: " + ex.Message);
            }

            if (!haveStatus && haveWin32)
            {
                snapshot.PowerOnline = (win32Status == 2 || win32Status == 3 || win32Status == 6 ||
                                        win32Status == 7 || win32Status == 8 || win32Status == 9);
                snapshot.Charging = (win32Status == 6 || win32Status == 7 || win32Status == 8 || win32Status == 9);
                snapshot.Discharging = (win32Status == 1 || win32Status == 4 || win32Status == 5);
            }

            if (snapshot.Percent < 0 && snapshot.RemainingCapacity > 0)
            {
                try
                {
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                        "root\\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                    {
                        ManagementObjectCollection results = searcher.Get();
                        foreach (ManagementObject mo in results)
                        {
                            using (mo)
                            {
                                int full = GetInt(mo, "FullChargedCapacity", 0);
                                if (full > 0)
                                {
                                    snapshot.Percent = (int)Math.Round(snapshot.RemainingCapacity * 100.0 / full);
                                }
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("BatteryFullChargedCapacity: " + ex.Message);
                }
            }

            if (snapshot.Percent > 100) snapshot.Percent = 100;
            if (snapshot.Percent < -1) snapshot.Percent = -1;

            if (!haveWin32 && !haveStatus)
            {
                snapshot.Error = errors.Count > 0 ? string.Join("；", errors.ToArray()) : "未找到电池信息";
                snapshot.Percent = -1;
            }

            return snapshot;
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

        private static int GetInt(ManagementObject mo, string property, int fallback)
        {
            try
            {
                object v = mo[property];
                if (v == null) return fallback;
                return Convert.ToInt32(v);
            }
            catch { return fallback; }
        }

        private static bool GetBool(ManagementObject mo, string property)
        {
            try
            {
                object v = mo[property];
                if (v is bool) return (bool)v;
                return Convert.ToInt32(v) != 0;
            }
            catch { return false; }
        }
    }

    /// <summary>Static machine identification for the UI and diagnostics.</summary>
    public static class SystemIdentity
    {
        public static string GetModel()
        {
            string model = Query("root\\CIMV2", "SELECT Model FROM Win32_ComputerSystem", "Model");
            if (string.IsNullOrEmpty(model)) model = "未知机型";
            return model;
        }

        public static string GetBiosVersion()
        {
            string bios = Query("root\\CIMV2", "SELECT SMBIOSBIOSVersion FROM Win32_BIOS", "SMBIOSBIOSVersion");
            if (string.IsNullOrEmpty(bios)) bios = "未知";
            return bios;
        }

        private static string Query(string ns, string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(ns, query))
                {
                    ManagementObjectCollection results = searcher.Get();
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            object value = mo[property];
                            return value == null ? "" : value.ToString();
                        }
                    }
                }
            }
            catch { }
            return "";
        }
    }
}
