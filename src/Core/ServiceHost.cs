using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace BatteryChargeLimit.Core
{
    public class BatteryChargeLimitService : ServiceBase
    {
        private GuardHost _host;

        public BatteryChargeLimitService()
        {
            ServiceName = AppInfo.ServiceName;
            CanStop = true;
            CanShutdown = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                _host = new GuardHost();
                _host.Start();
            }
            catch (Exception ex)
            {
                GuardLog.Write("ERROR", "服务启动失败：" + ex);
                throw;
            }
        }

        protected override void OnStop()
        {
            try
            {
                if (_host != null) _host.Stop();
            }
            catch (Exception ex)
            {
                GuardLog.Write("ERROR", "服务停止异常：" + ex.Message);
            }
        }

        protected override void OnShutdown()
        {
            OnStop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _host != null)
            {
                try { _host.Stop(); } catch { }
                _host = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Background guard + local RPC endpoint. All firmware access and all config
    /// writes happen here, serialized by one lock, so the GUI and CLI never touch
    /// the EC directly.
    /// </summary>
    public class GuardHost
    {
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly object _sync = new object();
        private int _stopping = 0;
        private Thread _workerThread;
        private Thread _pipeThread;
        private volatile NamedPipeServerStream _listener;

        private long _startedUtc;
        private string _serviceAccount = "";
        private string _model = "";
        private string _bios = "";

        private long _lastApplyUtc;
        private bool _lastApplyOk = true;
        private string _lastApplyMessage = "";
        private DateTime _nextRetryUtc = DateTime.MinValue;
        private int _healthCache = -1;
        private DateTime _healthCacheUtc = DateTime.MinValue;

        public void Start()
        {
            Paths.EnsureDataDir();
            _startedUtc = TimeUtil.NowMs();
            _serviceAccount = SafeAccountName();
            try
            {
                _model = SystemIdentity.GetModel();
                _bios = SystemIdentity.GetBiosVersion();
            }
            catch
            {
                _model = "未知机型";
                _bios = "未知";
            }

            GuardLog.Write("INFO", string.Format("守护服务启动 v{0}（账户：{1}，机型：{2}，BIOS：{3}）",
                AppInfo.Version, _serviceAccount, _model, _bios));

            _workerThread = new Thread(WorkerLoop);
            _workerThread.IsBackground = true;
            _workerThread.Name = "BclGuardWorker";
            _workerThread.Start();

            _pipeThread = new Thread(PipeLoop);
            _pipeThread.IsBackground = true;
            _pipeThread.Name = "BclPipeListener";
            _pipeThread.Start();
        }

        public void Stop()
        {
            // ServiceBase may call OnStop and then Dispose; only one stop pass is needed.
            if (System.Threading.Interlocked.Exchange(ref _stopping, 1) != 0) return;
            GuardLog.Write("INFO", "守护服务正在停止");
            _stop.Set();
            NamedPipeServerStream listener = _listener;
            if (listener != null)
            {
                try { listener.Dispose(); } catch { }
            }
            if (_workerThread != null)
            {
                try { _workerThread.Join(3000); } catch { }
            }
            if (_pipeThread != null)
            {
                try { _pipeThread.Join(1500); } catch { }
            }
            GuardLog.Write("INFO", "守护服务已停止");
        }

        private static string SafeAccountName()
        {
            try { return WindowsIdentity.GetCurrent().Name; }
            catch { return "SYSTEM"; }
        }

        // ------------------------------------------------------------------ worker

        private void WorkerLoop()
        {
            while (!_stop.WaitOne(0))
            {
                try
                {
                    DeviceState state = AutoGuardTick();
                    if (state != null) StatusStore.Save(state);
                }
                catch (Exception ex)
                {
                    GuardLog.Write("ERROR", "守护循环异常：" + ex.Message);
                }
                _stop.WaitOne(2000);
            }
        }

        private DeviceState AutoGuardTick()
        {
            lock (_sync)
            {
                string settingsError;
                AppSettings settings = SettingsStore.Load(out settingsError);

                if (settings.AutoApply)
                {
                    MiFirmware firmware = new MiFirmware();
                    MiReply read = firmware.GetLimit();

                    if (read.Ok)
                    {
                        if (read.Percent == settings.LimitPercent)
                        {
                            _nextRetryUtc = DateTime.MinValue;
                        }
                        else if (DateTime.UtcNow >= _nextRetryUtc)
                        {
                            GuardLog.Write("INFO", string.Format("自动重新应用：固件回读 {0}，设定 {1}",
                                Protocol.PercentLabel(read.Percent), Protocol.PercentLabel(settings.LimitPercent)));
                            MiReply applied = firmware.Apply(settings.LimitPercent);
                            RecordApply(applied, settings.LimitPercent, "自动重新应用");
                            if (applied.Ok)
                            {
                                _nextRetryUtc = DateTime.MinValue;
                            }
                            else
                            {
                                _nextRetryUtc = DateTime.UtcNow.AddSeconds(10);
                            }
                        }
                    }
                    else if (DateTime.UtcNow >= _nextRetryUtc)
                    {
                        GuardLog.Write("WARN", "自动守护无法读取固件状态：" + read.Error);
                        _nextRetryUtc = DateTime.UtcNow.AddSeconds(15);
                    }
                }

                return BuildStateLocked(settings, settingsError);
            }
        }

        private void RecordApply(MiReply reply, int targetPercent, string source)
        {
            _lastApplyUtc = TimeUtil.NowMs();
            _lastApplyOk = reply != null && reply.Ok;
            if (_lastApplyOk)
            {
                _lastApplyMessage = string.Format("{0}：目标 {1}，固件回读 {2}",
                    source, Protocol.PercentLabel(targetPercent), Protocol.PercentLabel(reply.Percent));
                GuardLog.Write("INFO", _lastApplyMessage);
            }
            else
            {
                _lastApplyMessage = reply != null && !string.IsNullOrEmpty(reply.Error)
                    ? reply.Error
                    : string.Format("{0}：设置 {1} 失败", source, Protocol.PercentLabel(targetPercent));
                GuardLog.Write("WARN", _lastApplyMessage);
            }
        }

        private DeviceState BuildStateLocked(AppSettings settings, string settingsError)
        {
            DeviceState state = new DeviceState();
            state.ServiceRunning = true;
            state.ServiceVersion = AppInfo.Version;
            state.ServiceAccount = _serviceAccount;
            state.ServiceStartedUtc = _startedUtc;
            state.Model = _model;
            state.BiosVersion = _bios;
            state.TimestampUtc = TimeUtil.NowMs();

            state.DesiredPercent = settings.LimitPercent;
            state.AutoApply = settings.AutoApply;
            state.SettingsError = settingsError ?? "";

            MiFirmware firmware = new MiFirmware();
            MiReply read = firmware.GetLimit();
            state.FirmwareOk = read.Ok;
            state.FirmwareError = read.Ok ? "" : read.Error;
            state.ActualPercent = read.Ok ? read.Percent : -1;
            state.ActualCode = read.Ok ? (int)read.Code : -1;
            state.FirmwareStatus = read.TransportOk ? (int)read.Status : -1;
            state.FirmwareInstance = read.InstanceName ?? "";

            BatterySnapshot battery = BatteryReader.Read();
            state.BatteryPercent = battery.Percent;
            state.BatteryName = battery.Name ?? "";
            state.PowerOnline = battery.PowerOnline;
            state.Charging = battery.Charging;
            state.Discharging = battery.Discharging;
            state.ChargeRateMw = battery.ChargeRateMw;
            state.DischargeRateMw = battery.DischargeRateMw;
            state.VoltageMv = battery.VoltageMv;
            state.RemainingCapacity = battery.RemainingCapacity;
            state.BatteryError = battery.Error ?? "";

            MiReply perf = firmware.GetPerfMode();
            state.PerfOk = perf.Ok;
            state.PerfMode = perf.Ok ? perf.PerfMode : -1;
            state.PerfStatus = perf.TransportOk ? (int)perf.Status : -1;
            state.PerfError = perf.Ok ? "" : perf.Error;

            int chargerFlag = firmware.GetChargerFlag();
            state.ChargerFlag = chargerFlag;
            // 0x00 means a 140W+ adapter is attached; 0x01 means weaker/no adapter.
            state.Charger140 = chargerFlag == 0x00;

            if (read.Ok)
            {
                if (_healthCacheUtc == DateTime.MinValue || DateTime.UtcNow - _healthCacheUtc >= TimeSpan.FromSeconds(60))
                {
                    _healthCache = firmware.GetBatteryHealth();
                    _healthCacheUtc = DateTime.UtcNow;
                }
            }
            state.BatteryHealthPercent = _healthCache;

            state.LastApplyUtc = _lastApplyUtc;
            state.LastApplyOk = _lastApplyOk;
            state.LastApplyMessage = _lastApplyMessage ?? "";
            return state;
        }

        // ------------------------------------------------------------------ pipe RPC

        private void PipeLoop()
        {
            while (!_stop.WaitOne(0))
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = CreatePipeServer();
                    _listener = server;
                    server.WaitForConnection();
                    _listener = null;
                    NamedPipeServerStream connected = server;
                    server = null;
                    ThreadPool.QueueUserWorkItem(delegate(object state) { HandleClient((NamedPipeServerStream)state); }, connected);
                }
                catch (ObjectDisposedException)
                {
                    if (_stop.WaitOne(0)) break;
                }
                catch (Exception ex)
                {
                    if (!_stop.WaitOne(0))
                    {
                        GuardLog.Write("WARN", "管道监听异常：" + ex.Message);
                        _stop.WaitOne(300);
                    }
                }
                finally
                {
                    if (server != null)
                    {
                        try { server.Dispose(); } catch { }
                    }
                }
            }
        }

        private static NamedPipeServerStream CreatePipeServer()
        {
            PipeSecurity security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                PipeAccessRights.ReadWrite, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));

            return new NamedPipeServerStream(AppInfo.PipeName, PipeDirection.InOut, 12,
                PipeTransmissionMode.Byte, PipeOptions.None, 8192, 8192, security);
        }

        private const int ErrorPipeLocal = 229;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetNamedPipeClientComputerName(IntPtr pipe, StringBuilder clientComputerName, uint clientComputerNameLength);

        /// <summary>
        /// The pipe DACL allows authenticated users so that the unelevated GUI and CLI
        /// can connect. Named pipes can also be reached over SMB by a remote
        /// authenticated user, so reject any client that is not on this computer
        /// before reading a single byte from it.
        /// </summary>
        private static bool IsLocalPipeClient(NamedPipeServerStream server, out string detail)
        {
            detail = "";
            try
            {
                StringBuilder buffer = new StringBuilder(256);
                // The length parameter is in bytes, not characters.
                bool ok = GetNamedPipeClientComputerName(server.SafePipeHandle.DangerousGetHandle(), buffer, 512);
                int error = Marshal.GetLastWin32Error();
                if (!ok)
                {
                    // A successful local connection can report ERROR_PIPE_LOCAL.
                    if (error == ErrorPipeLocal) return true;
                    detail = "GetNamedPipeClientComputerName failed, error=" + error;
                    return false;
                }

                string name = buffer.ToString().Trim();
                if (name.Length == 0) return true;
                string[] localNames = new string[]
                {
                    Environment.MachineName,
                    Environment.GetEnvironmentVariable("COMPUTERNAME") ?? "",
                    "localhost",
                    "."
                };
                for (int i = 0; i < localNames.Length; i++)
                {
                    if (localNames[i].Length > 0 && string.Equals(name, localNames[i], StringComparison.OrdinalIgnoreCase)) return true;
                }
                detail = "remote computer=" + name;
                return false;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        private void HandleClient(NamedPipeServerStream server)
        {
            try
            {
                using (server)
                {
                    string clientDetail;
                    if (!IsLocalPipeClient(server, out clientDetail))
                    {
                        GuardLog.Write("WARN", "拒绝非本机管道连接（" + clientDetail + "）");
                        return;
                    }

                    UTF8Encoding utf8 = new UTF8Encoding(false);
                    StreamReader reader = new StreamReader(server, utf8);
                    StreamWriter writer = new StreamWriter(server, utf8);
                    writer.AutoFlush = true;

                    string line = reader.ReadLine();
                    if (line == null) return;

                    PipeResponse response;
                    try
                    {
                        PipeRequest request = Json.Deserialize<PipeRequest>(line);
                        if (request == null) request = new PipeRequest();
                        response = HandleRequest(request);
                    }
                    catch (Exception ex)
                    {
                        response = new PipeResponse();
                        response.Ok = false;
                        response.Error = "请求格式无效：" + ex.Message;
                    }

                    writer.WriteLine(Json.Serialize(response));
                }
            }
            catch (Exception ex)
            {
                GuardLog.Write("WARN", "管道客户端处理异常：" + ex.Message);
            }
        }

        private PipeResponse HandleRequest(PipeRequest request)
        {
            PipeResponse response = new PipeResponse();
            string cmd = (request.Cmd ?? "").Trim().ToLowerInvariant();

            try
            {
                lock (_sync)
                {
                    string settingsError;
                    AppSettings settings = SettingsStore.Load(out settingsError);

                    switch (cmd)
                    {
                        case "status":
                            response.Ok = true;
                            response.State = BuildStateLocked(settings, settingsError);
                            break;

                        case "set":
                            if (!Protocol.IsSupportedPercent(request.Limit))
                            {
                                response.Ok = false;
                                response.Error = string.Format("不支持的充电上限：{0}%（可选 40 / 50 / 60 / 70 / 80 / 100）", request.Limit);
                                response.State = BuildStateLocked(settings, settingsError);
                                break;
                            }
                            {
                                MiFirmware firmware = new MiFirmware();
                                MiReply applied = firmware.Apply(request.Limit);
                                RecordApply(applied, request.Limit, "手动设置");
                                if (applied.Ok)
                                {
                                    settings.LimitPercent = request.Limit;
                                    try
                                    {
                                        SettingsStore.Save(settings);
                                        settingsError = "";
                                    }
                                    catch (Exception ex)
                                    {
                                        response.Ok = false;
                                        response.Error = "已写入固件，但保存设置失败：" + ex.Message;
                                        response.State = BuildStateLocked(settings, settingsError);
                                        break;
                                    }
                                    _nextRetryUtc = DateTime.MinValue;
                                    response.Ok = true;
                                }
                                else
                                {
                                    response.Ok = false;
                                    response.Error = applied.Error;
                                }
                                response.State = BuildStateLocked(settings, settingsError);
                            }
                            break;

                        case "setautoapply":
                        case "auto":
                            settings.AutoApply = request.Enabled;
                            try
                            {
                                SettingsStore.Save(settings);
                                settingsError = "";
                            }
                            catch (Exception ex)
                            {
                                response.Ok = false;
                                response.Error = "保存设置失败：" + ex.Message;
                                response.State = BuildStateLocked(settings, settingsError);
                                break;
                            }
                            _nextRetryUtc = DateTime.MinValue;
                            GuardLog.Write("INFO", request.Enabled ? "自动重新应用：已启用" : "自动重新应用：已暂停");
                            response.Ok = true;
                            response.State = BuildStateLocked(settings, settingsError);
                            break;

                        case "reapply":
                            {
                                MiFirmware firmware = new MiFirmware();
                                MiReply applied = firmware.Apply(settings.LimitPercent);
                                RecordApply(applied, settings.LimitPercent, "手动重新应用");
                                response.Ok = applied.Ok;
                                response.Error = applied.Ok ? "" : applied.Error;
                                _nextRetryUtc = applied.Ok ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(10);
                                response.State = BuildStateLocked(settings, settingsError);
                            }
                            break;

                        case "setperf":
                            {
                                if (!PerfModes.IsSelectable(request.Mode))
                                {
                                    response.Ok = false;
                                    response.Error = string.Format("不支持的性能模式：0x{0:X2}", request.Mode);
                                    response.State = BuildStateLocked(settings, settingsError);
                                    break;
                                }
                                MiFirmware firmware = new MiFirmware();
                                MiReply changed = firmware.SetPerfMode(request.Mode);
                                if (changed.Ok)
                                {
                                    GuardLog.Write("INFO", string.Format("性能模式：{0}（代码 0x{1:X2}）", PerfModes.Label(changed.PerfMode), changed.PerfMode));
                                    response.Ok = true;
                                }
                                else
                                {
                                    GuardLog.Write("WARN", changed.Error);
                                    response.Ok = false;
                                    response.Error = changed.Error;
                                }
                                response.State = BuildStateLocked(settings, settingsError);
                            }
                            break;

                        case "selftest":
                            response.Checks = RunSelfTestLocked(settings, settingsError);
                            response.Ok = true;
                            response.State = BuildStateLocked(settings, settingsError);
                            break;

                        default:
                            response.Ok = false;
                            response.Error = "未知命令：" + request.Cmd;
                            response.State = BuildStateLocked(settings, settingsError);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                GuardLog.Write("ERROR", "处理请求失败：" + ex);
                response.Ok = false;
                response.Error = "后台服务处理失败：" + ex.Message;
            }

            return response;
        }

        private CheckItem[] RunSelfTestLocked(AppSettings settings, string settingsError)
        {
            List<CheckItem> checks = new List<CheckItem>();

            checks.Add(new CheckItem("后台守护服务", "ok",
                string.Format("v{0} 正在以 {1} 运行，本机管道通信正常", AppInfo.Version, _serviceAccount)));

            checks.Add(new CheckItem("设备信息", "ok",
                string.Format("{0} · BIOS {1}", _model, _bios)));

            MiFirmware firmware = new MiFirmware();
            MiReply read = firmware.GetLimit();
            if (!read.TransportOk)
            {
                checks.Add(new CheckItem("充电控制接口", "fail", read.Error));
                checks.Add(new CheckItem("固件只读查询", "fail", "接口不可用，无法读取充电阈值"));
            }
            else
            {
                checks.Add(new CheckItem("充电控制接口", "ok",
                    string.Format("已找到 {0}（实例 {1}）", Protocol.WmiClass, read.InstanceName)));
                if (read.Ok)
                {
                    checks.Add(new CheckItem("固件只读查询", "ok",
                        string.Format("状态 0x{0:X2}，当前上限 {1}（代码 0x{2:X2}）",
                            read.Status, Protocol.PercentLabel(read.Percent), read.Code)));
                }
                else
                {
                    checks.Add(new CheckItem("固件只读查询", "fail", read.Error));
                }
            }

            BatterySnapshot battery = BatteryReader.Read();
            if (battery.Percent >= 0)
            {
                checks.Add(new CheckItem("电池电量读取", "ok",
                    string.Format("{0}：{1}% · {2}", battery.Name, battery.Percent, DescribePower(battery))));
            }
            else
            {
                checks.Add(new CheckItem("电池电量读取", "warn", string.IsNullOrEmpty(battery.Error) ? "未读取到电池信息" : battery.Error));
            }

            MiReply perf = firmware.GetPerfMode();
            if (perf.Ok)
            {
                int flag = firmware.GetChargerFlag();
                string adapterText = !battery.PowerOnline ? "未接通电源" : (flag == 0x00 ? "140W 适配器（狂暴模式可用）" : "非 140W 适配器（快速模式可用）");
                checks.Add(new CheckItem("性能模式", "ok",
                    string.Format("当前 {0}（0x{1:X2}）· 供电：{2}；{3}", PerfModes.Label(perf.PerfMode), perf.PerfMode, DescribePower(battery), adapterText)));
            }
            else
            {
                checks.Add(new CheckItem("性能模式", "warn", string.IsNullOrEmpty(perf.Error) ? "无法读取性能模式" : perf.Error));
            }

            if (string.IsNullOrEmpty(settingsError))
            {
                checks.Add(new CheckItem("配置文件", "ok",
                    string.Format("上限 {0}，自动应用{1}", Protocol.PercentLabel(settings.LimitPercent), settings.AutoApply ? "已启用" : "已暂停")));
            }
            else
            {
                checks.Add(new CheckItem("配置文件", "warn", settingsError));
            }

            if (settings.AutoApply)
            {
                checks.Add(new CheckItem("自动重新应用", "ok", "已启用：每 2 秒校验一次，固件被重置或电源状态变化后会自动重新应用"));
            }
            else
            {
                checks.Add(new CheckItem("自动重新应用", "warn", "已暂停：开机、唤醒或电源切换后不会自动恢复上限"));
            }

            if (read.Ok)
            {
                if (read.Percent == settings.LimitPercent)
                {
                    checks.Add(new CheckItem("设定与固件一致性", "ok",
                        string.Format("设定 {0}，固件回读 {1}", Protocol.PercentLabel(settings.LimitPercent), Protocol.PercentLabel(read.Percent))));
                }
                else
                {
                    string detail = string.Format("固件回读 {0} 与设定 {1} 不一致", Protocol.PercentLabel(read.Percent), Protocol.PercentLabel(settings.LimitPercent));
                    checks.Add(new CheckItem("设定与固件一致性", "warn",
                        settings.AutoApply ? detail + "，守护服务会自动重试" : detail + "（自动应用已暂停，可手动点击应用）"));
                }
            }

            if (_lastApplyUtc > 0)
            {
                checks.Add(new CheckItem("最近一次应用", _lastApplyOk ? "ok" : "warn",
                    string.Format("{0} · {1}", TimeUtil.FormatLocal(_lastApplyUtc), _lastApplyMessage)));
            }

            return checks.ToArray();
        }

        private static string DescribePower(BatterySnapshot b)
        {
            if (b.PowerOnline && b.Charging) return "已接通电源，正在充电";
            if (b.PowerOnline && !b.Charging) return "已接通电源，未充电";
            if (b.Discharging) return "正在使用电池";
            return "电源状态未知";
        }
    }
}
