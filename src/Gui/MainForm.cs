using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BatteryChargeLimit.Core;
using BatteryChargeLimit.Ui;

namespace BatteryChargeLimit.Gui
{
    internal sealed partial class MainForm : Form
    {
        private static readonly int[] TilePercents = new int[] { 40, 50, 60, 70, 80, 100 };
        private static readonly string[] TileLabels = new string[]
        {
            "极致保护", "深度保护", "保守模式", "均衡模式", "日常保护 · 推荐", "不限制 · 充满"
        };

        private enum ScreenMode { Connecting, Dashboard, Performance, Setup, Diagnostics, About }
        private enum HitArea
        {
            None, Titlebar, Preset40, Preset50, Preset60, Preset70, Preset80, Preset100,
            Apply, GuardToggle, Minimize, Close, Install, Retry,
            NavBattery, NavPerformance, NavDiagnostics, NavAbout,
            PerfEco, PerfQuiet, PerfSmart, PerfFast, PerfBeast,
            DiagLog, DiagRetest, DiagReapply, AboutLog, AboutInstall
        }

        private float _scale = 1f;
        private FluentFonts _fonts;
        private ScreenMode _screen = ScreenMode.Connecting;
        private DeviceState _state;

        private int _selectedPercent = -1;
        private int _lastDesired = -1;
        private bool _userTouchedSelection = false;

        private bool _busy = false;
        private string _busyAction = "";
        private string _actionError = "";
        private int _perfTarget = -1;
        private bool _statusInFlight = false;
        private bool _closing = false;

        private bool _installing = false;
        private string _setupMessage = "";
        private bool _setupError = false;
        private bool _serviceInstalled = false;
        private string _serviceStatus = "未安装";

        private bool _diagLoading = false;
        private CheckItem[] _diagChecks = null;
        private string _diagError = "";
        private string _diagMessage = "";

        private int _spinPhase = 0;
        private int _connectAttempts = 0;

        private HitArea _hover = HitArea.None;
        private HitArea _pressed = HitArea.None;

        private System.Windows.Forms.Timer _pollTimer;
        private System.Windows.Forms.Timer _animTimer;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem[] _trayLimitItems;
        private ToolStripMenuItem _trayAutoItem;
        private ToolStripMenuItem _trayDiagItem;
        private bool _trayTipShown = false;

        private Icon _formIcon;
        private Icon _trayIcon;
        private Bitmap _logo;

        public MainForm()
        {
            Text = AppInfo.ProductName + " · " + AppInfo.EnglishName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = FluentColors.WindowBackground;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int corner = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
                int dark = 0;   // light mode: keep native caption hints/dark-mode textures light
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            float dpiScale = 1f;
            try
            {
                using (Graphics probe = CreateGraphics())
                {
                    dpiScale = Math.Max(1f, probe.DpiX / 96f);
                }
            }
            catch { }

            float fit = Math.Min((wa.Width - 48f) / FluentLayout.WindowWidth, (wa.Height - 48f) / FluentLayout.WindowHeight);
            float scale = Math.Min(dpiScale, fit);
            if (scale < 0.60f) scale = 0.60f;
            if (scale > 2.5f) scale = 2.5f;
            _scale = scale;

            _fonts = new FluentFonts(_scale);
            LoadIcons();
            Font = _fonts.Ui(12f, FontStyle.Regular);

            ClientSize = new Size((int)Math.Round(FluentLayout.WindowWidth * _scale), (int)Math.Round(FluentLayout.WindowHeight * _scale));
            int left = wa.Left + (wa.Width - Width) / 2;
            int top = wa.Top + (wa.Height - Height) / 2;
            Location = new Point(Math.Max(wa.Left, left), Math.Max(wa.Top, top));

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 2000;
            _pollTimer.Tick += delegate { OnPollTick(); };
            _pollTimer.Start();

            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 65;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();

            SetupTray();
            RefreshServiceInfo();
            UpdateTray();
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            StartStatusRequest();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && !_trayTipShown && _tray != null)
            {
                _trayTipShown = true;
                try
                {
                    _tray.ShowBalloonTip(2500, "电池充电上限仍在运行",
                        "充电上限由后台守护服务持续保护；双击托盘图标可重新打开界面。", ToolTipIcon.Info);
                }
                catch { }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            if (_pollTimer != null) _pollTimer.Stop();
            if (_animTimer != null) _animTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                    _tray = null;
                }
                if (_trayMenu != null) { _trayMenu.Dispose(); _trayMenu = null; }
                if (_pollTimer != null) { _pollTimer.Dispose(); _pollTimer = null; }
                if (_animTimer != null) { _animTimer.Dispose(); _animTimer = null; }
                if (_logo != null) { _logo.Dispose(); _logo = null; }
                if (_trayIcon != null) { _trayIcon.Dispose(); _trayIcon = null; }
                if (_formIcon != null) { _formIcon.Dispose(); _formIcon = null; }
                if (_fonts != null) { _fonts.Dispose(); _fonts = null; }
            }
            catch { }
            base.OnFormClosed(e);
        }

        private void LoadIcons()
        {
            const string resourceName = "BatteryChargeLimit.app.ico";
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        _formIcon = new Icon(s);
                        Icon = _formIcon;
                    }
                }
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        using (Icon tmp = new Icon(s, new Size(128, 128)))
                        {
                            _logo = tmp.ToBitmap();
                        }
                    }
                }
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        _trayIcon = new Icon(s, SystemInformation.SmallIconSize);
                    }
                }
            }
            catch
            {
                _logo = null;
            }
        }

        // ------------------------------------------------------------------ tray

        private void SetupTray()
        {
            try
            {
                _tray = new NotifyIcon();
                _tray.Icon = _trayIcon != null ? _trayIcon : SystemIcons.Application;
                _tray.Text = AppInfo.ProductName;
                _tray.Visible = true;

                _trayMenu = new ContextMenuStrip();
                _trayMenu.ShowImageMargin = false;

                ToolStripMenuItem open = new ToolStripMenuItem("打开主界面");
                open.Font = new Font(open.Font, FontStyle.Bold);
                open.Click += delegate { RestoreWindow(); };
                _trayMenu.Items.Add(open);
                _trayMenu.Items.Add(new ToolStripSeparator());

                _trayLimitItems = new ToolStripMenuItem[TilePercents.Length];
                for (int i = 0; i < TilePercents.Length; i++)
                {
                    int pct = TilePercents[i];
                    ToolStripMenuItem item = new ToolStripMenuItem(pct + "% · " + TileLabels[i]);
                    item.Click += delegate { ApplyFromTray(pct); };
                    _trayLimitItems[i] = item;
                    _trayMenu.Items.Add(item);
                }

                _trayMenu.Items.Add(new ToolStripSeparator());
                _trayAutoItem = new ToolStripMenuItem("自动重新应用");
                _trayAutoItem.Click += delegate { ToggleAutoFromTray(); };
                _trayMenu.Items.Add(_trayAutoItem);

                _trayDiagItem = new ToolStripMenuItem("诊断与日志…");
                _trayDiagItem.Click += delegate { RestoreWindow(); OpenDiagnostics(); };
                _trayMenu.Items.Add(_trayDiagItem);
                _trayMenu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem exit = new ToolStripMenuItem("退出界面（守护服务继续运行）");
                exit.Click += delegate { Close(); };
                _trayMenu.Items.Add(exit);

                _trayMenu.Opening += delegate { UpdateTray(); };
                _tray.ContextMenuStrip = _trayMenu;
                _tray.DoubleClick += delegate { RestoreWindow(); };
            }
            catch
            {
                _tray = null;
            }
        }

        private void UpdateTray()
        {
            if (_tray == null) return;
            try
            {
                if (_state == null)
                {
                    _tray.Text = "电池充电上限 · 服务未连接";
                }
                else
                {
                    string limitText = _state.FirmwareOk ? Protocol.PercentLabel(_state.ActualPercent) : "未知";
                    string batteryText = _state.BatteryPercent >= 0 ? _state.BatteryPercent + "%" : "未知";
                    _tray.Text = "电池充电上限 · 固件 " + limitText + " · 电量 " + batteryText;
                }

                bool enabled = _state != null && !_busy;
                if (_trayLimitItems != null)
                {
                    for (int i = 0; i < _trayLimitItems.Length; i++)
                    {
                        if (_trayLimitItems[i] == null) continue;
                        _trayLimitItems[i].Enabled = enabled;
                        _trayLimitItems[i].Checked = _state != null && _state.FirmwareOk && _state.ActualPercent == TilePercents[i];
                    }
                }
                if (_trayAutoItem != null)
                {
                    _trayAutoItem.Enabled = enabled;
                    _trayAutoItem.Checked = _state != null && _state.AutoApply;
                    _trayAutoItem.Text = "自动重新应用（" + (_state != null && _state.AutoApply ? "已启用" : "已暂停") + "）";
                }
                if (_trayDiagItem != null) _trayDiagItem.Enabled = !_busy;
            }
            catch { }
        }

        private void ApplyFromTray(int pct)
        {
            if (_state == null || _busy) return;
            if (_screen != ScreenMode.Dashboard)
            {
                _perfTarget = -1;
                _screen = ScreenMode.Dashboard;
                _diagLoading = false;
                _diagError = "";
                _diagMessage = "";
                _hover = HitArea.None;
                _pressed = HitArea.None;
            }
            _selectedPercent = pct;
            _userTouchedSelection = true;
            _actionError = "";
            if (CanApply())
            {
                ApplySelected();
            }
            else
            {
                Invalidate();
            }
        }

        private void ToggleAutoFromTray()
        {
            if (_state == null || _busy) return;
            ToggleAutoApply();
        }

        private void RestoreWindow()
        {
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Show();
                Activate();
                BringToFront();
            }
            catch { }
        }

        private void OnPollTick()
        {
            if (_closing) return;
            if (_screen == ScreenMode.Setup || _screen == ScreenMode.Connecting) RefreshServiceInfo();
            if (!_busy && !_statusInFlight) StartStatusRequest();
        }

        private void OnAnimTick()
        {
            if (_closing) return;
            bool animate = _busy || _installing || _diagLoading || _screen == ScreenMode.Connecting;
            if (!animate) return;
            _spinPhase = (_spinPhase + 17) % 360;
            Invalidate();
        }

        private void RefreshServiceInfo()
        {
            try
            {
                bool installed;
                string status = ServiceInstaller.GetStatusText(out installed);
                if (installed != _serviceInstalled || status != _serviceStatus)
                {
                    _serviceInstalled = installed;
                    _serviceStatus = status;
                    if (_screen == ScreenMode.Setup || _screen == ScreenMode.Connecting) Invalidate();
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ status / actions

        private void StartStatusRequest()
        {
            if (_closing || _busy || _statusInFlight) return;
            _statusInFlight = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse response = null;
                try { response = ServiceClient.Status(out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    response = new PipeResponse();
                    response.Error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _statusInFlight = false;
                        HandleStatusResponse(response, connected);
                    }));
                }
                catch
                {
                    _statusInFlight = false;
                }
            });
        }

        private void HandleStatusResponse(PipeResponse response, bool connected)
        {
            if (_closing) return;
            bool ok = connected && response != null && response.State != null;
            if (ok)
            {
                bool reconnected = _state == null;
                _connectAttempts = 0;
                _actionError = "";
                if (reconnected)
                {
                    _selectedPercent = response.State.DesiredPercent;
                    _lastDesired = response.State.DesiredPercent;
                    _userTouchedSelection = false;
                }
                if (_screen == ScreenMode.Setup || _screen == ScreenMode.Connecting)
                {
                    _screen = ScreenMode.Dashboard;
                    _setupMessage = "";
                    _setupError = false;
                    _hover = HitArea.None;
                    _pressed = HitArea.None;
                    RefreshServiceInfo();
                }
                AdoptState(response.State, false);
                return;
            }

            bool hadState = _state != null;
            _state = null;
            _connectAttempts++;
            RefreshServiceInfo();
            if (_screen == ScreenMode.Diagnostics)
            {
                _diagLoading = false;
                _busy = false;
                _busyAction = "";
                _diagError = "与后台守护服务的连接已中断";
            }
            if (_screen == ScreenMode.Connecting && _connectAttempts < 3 &&
                _serviceInstalled && (_serviceStatus == "运行中" || _serviceStatus == "正在启动"))
            {
                _screen = ScreenMode.Connecting;
            }
            else if (_screen != ScreenMode.Setup)
            {
                _screen = ScreenMode.Setup;
                _busy = false;
                _busyAction = "";
                _hover = HitArea.None;
                _pressed = HitArea.None;
                if (hadState && !_installing)
                {
                    _setupMessage = "与后台守护服务的连接已中断。服务恢复后会自动重连，也可以点击下方按钮修复。";
                    _setupError = false;
                }
            }
            UpdateTray();
            Invalidate();
        }

        private void AdoptState(DeviceState state, bool fromApply)
        {
            if (state == null) return;
            _state = state;
            if (_selectedPercent < 0 || fromApply)
            {
                _selectedPercent = state.DesiredPercent;
                _lastDesired = state.DesiredPercent;
                _userTouchedSelection = false;
            }
            else if (state.DesiredPercent != _lastDesired)
            {
                if (!_userTouchedSelection || _selectedPercent == _lastDesired)
                {
                    _selectedPercent = state.DesiredPercent;
                    _userTouchedSelection = false;
                }
                _lastDesired = state.DesiredPercent;
            }
            UpdateTray();
            Invalidate();
        }

        private void SelectPercent(int pct)
        {
            if (_busy || _state == null || _screen != ScreenMode.Dashboard) return;
            if (_selectedPercent == pct) return;
            _selectedPercent = pct;
            _userTouchedSelection = true;
            _actionError = "";
            Invalidate();
        }

        private void Navigate(ScreenMode page)
        {
            if (_state == null || _busy) return;
            if (page == ScreenMode.Diagnostics)
            {
                OpenDiagnostics();
                return;
            }
            _hover = HitArea.None;
            _pressed = HitArea.None;
            _perfTarget = -1;
            _diagLoading = false;
            _diagError = "";
            _diagMessage = "";
            _screen = page;
            Invalidate();
            if (page == ScreenMode.About) UpdateTray();
        }

        private void SelectPerformanceMode(int mode)
        {
            if (_busy || _state == null || _screen != ScreenMode.Performance) return;
            if (_state.PerfOk && _state.PerfMode == mode) return;
            int target = mode;
            _busy = true;
            _busyAction = "perf";
            _perfTarget = target;
            _actionError = "";
            _pressed = HitArea.None;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse response = null;
                try { response = ServiceClient.SetPerfMode(target, out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    response = new PipeResponse();
                    response.Error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnPerfDone(response, connected, target); }));
                }
                catch { _busy = false; _busyAction = ""; _perfTarget = -1; }
            });
        }

        private void OnPerfDone(PipeResponse response, bool connected, int target)
        {
            if (_closing) return;
            _busy = false;
            _busyAction = "";
            _perfTarget = -1;
            if (!connected)
            {
                _state = null;
                _screen = ScreenMode.Setup;
                _setupMessage = "与后台守护服务的连接已中断，未能切换性能模式。";
                _setupError = false;
                RefreshServiceInfo();
                UpdateTray();
                Invalidate();
                return;
            }
            if (response != null && response.State != null) AdoptState(response.State, false);
            if (response != null && response.Ok)
            {
                _actionError = "";
            }
            else
            {
                _actionError = response != null && !string.IsNullOrEmpty(response.Error) ? response.Error : "切换性能模式失败";
                RestoreWindowIfMinimized();
                ShowError("切换性能模式失败", _actionError + "\r\n\r\n提示：快速模式适用于 100W PD 等非 140W 适配器；狂暴模式需要 140W 适配器；两者都必须插电。若固件仍拒绝，请检查适配器连接后重试。\r\n" + Paths.LogPath);
            }
            UpdateTray();
            Invalidate();
        }

        private bool CanApply()
        {
            if (_busy || _state == null || _screen != ScreenMode.Dashboard) return false;
            if (!_state.FirmwareOk) return true;
            if (_selectedPercent != _state.DesiredPercent) return true;
            if (_state.ActualPercent != _selectedPercent) return true;
            if (!string.IsNullOrEmpty(_state.SettingsError)) return true;
            return false;
        }

        private void ApplySelected()
        {
            if (_busy || _state == null || _screen != ScreenMode.Dashboard) return;
            if (!CanApply()) return;
            int target = _selectedPercent;
            _busy = true;
            _busyAction = "apply";
            _actionError = "";
            _pressed = HitArea.None;
            UpdateTray();
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse response = null;
                try { response = ServiceClient.SetLimit(target, out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    response = new PipeResponse();
                    response.Error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnApplyDone(response, connected, target); }));
                }
                catch { _busy = false; _busyAction = ""; }
            });
        }

        private void OnApplyDone(PipeResponse response, bool connected, int target)
        {
            if (_closing) return;
            _busy = false;
            _busyAction = "";
            if (!connected)
            {
                bool had = _state != null;
                _state = null;
                _screen = ScreenMode.Setup;
                _setupMessage = "与后台守护服务的连接已中断，未能应用设置。请检查服务后重试。";
                _setupError = false;
                RefreshServiceInfo();
                UpdateTray();
                Invalidate();
                if (had) ShowError("应用失败", "与后台守护服务的连接已中断。\r\n请确认服务正在运行，然后重试。");
                return;
            }

            if (response != null && response.State != null) AdoptState(response.State, response.Ok);
            if (response != null && response.Ok)
            {
                _selectedPercent = _state != null ? _state.DesiredPercent : target;
                _userTouchedSelection = false;
                _lastDesired = _selectedPercent;
                _actionError = "";
                if (WindowState == FormWindowState.Minimized && _tray != null)
                {
                    string msg = target == 100 ? "已关闭充电上限，可充满到 100%" : "已开启充电上限：" + target + "%";
                    try { _tray.ShowBalloonTip(2200, "电池充电上限", msg, ToolTipIcon.Info); } catch { }
                }
            }
            else
            {
                _actionError = response != null && !string.IsNullOrEmpty(response.Error) ? response.Error : "设置充电上限失败";
                RestoreWindowIfMinimized();
                ShowError("设置失败", _actionError + "\r\n\r\n可在“诊断”页运行自检，或查看日志：" + Paths.LogPath);
            }
            UpdateTray();
            Invalidate();
        }

        private void ToggleAutoApply()
        {
            if (_busy || _state == null) return;
            bool target = !_state.AutoApply;
            _busy = true;
            _busyAction = "auto";
            _actionError = "";
            _pressed = HitArea.None;
            UpdateTray();
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse response = null;
                try { response = ServiceClient.SetAutoApply(target, out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    response = new PipeResponse();
                    response.Error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnToggleDone(response, connected, target); }));
                }
                catch { _busy = false; _busyAction = ""; }
            });
        }

        private void OnToggleDone(PipeResponse response, bool connected, bool target)
        {
            if (_closing) return;
            _busy = false;
            _busyAction = "";
            if (!connected)
            {
                _state = null;
                _screen = ScreenMode.Setup;
                _setupMessage = "与后台守护服务的连接已中断，未能修改自动应用状态。";
                _setupError = false;
                RefreshServiceInfo();
                UpdateTray();
                Invalidate();
                return;
            }
            if (response != null && response.State != null) AdoptState(response.State, false);
            if (response != null && response.Ok)
            {
                _actionError = "";
                if (WindowState == FormWindowState.Minimized && _tray != null)
                {
                    try { _tray.ShowBalloonTip(1800, "电池充电上限", target ? "自动重新应用已启用" : "自动重新应用已暂停", ToolTipIcon.Info); } catch { }
                }
            }
            else
            {
                _actionError = response != null && !string.IsNullOrEmpty(response.Error) ? response.Error : "修改自动应用状态失败";
                RestoreWindowIfMinimized();
                ShowError("操作失败", _actionError);
            }
            UpdateTray();
            Invalidate();
        }

        private void InstallService()
        {
            if (_installing) return;
            _installing = true;
            _setupError = false;
            _setupMessage = "正在请求管理员权限并安装守护服务…";
            _pressed = HitArea.None;
            _hover = HitArea.None;
            UpdateTray();
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool launched = false;
                int code = -1;
                string error = "";
                try { launched = ServiceInstaller.RunElevatedSelf("--install-service", out code, out error); }
                catch (Exception ex) { error = ex.Message; }
                bool ok = launched && code == 0;
                string detail = "";
                if (!ok)
                {
                    detail = string.IsNullOrEmpty(error) ? GuardLog.Tail(Paths.InstallLogPath, 8) : error;
                    if (string.IsNullOrEmpty(detail)) detail = "安装助手退出码 " + code;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnInstallDone(ok, detail); }));
                }
                catch { _installing = false; }
            });
        }

        private void OnInstallDone(bool ok, string detail)
        {
            if (_closing) return;
            _installing = false;
            RefreshServiceInfo();
            if (ok)
            {
                _setupMessage = "守护服务已安装，正在连接…";
                _setupError = false;
                _connectAttempts = 0;
                _serviceInstalled = true;
                _serviceStatus = "正在启动";
                Invalidate();
                StartStatusRequest();
            }
            else
            {
                _setupMessage = "安装失败，请查看日志后重试。";
                _setupError = true;
                Invalidate();
                ShowError("安装失败",
                    "无法安装并启动后台守护服务。\r\n\r\n" + detail +
                    "\r\n\r\n安装日志：" + Paths.InstallLogPath +
                    "\r\n守护日志：" + Paths.LogPath);
            }
        }

        private void RetryConnect()
        {
            if (_installing) return;
            _setupMessage = "正在重新检测服务状态…";
            _setupError = false;
            _connectAttempts = 0;
            RefreshServiceInfo();
            Invalidate();
            StartStatusRequest();
        }

        private void ShowError(string title, string message)
        {
            try
            {
                MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        private void RestoreWindowIfMinimized()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        }

        // ------------------------------------------------------------------ diagnostics / about

        private void OpenDiagnostics()
        {
            if (_screen == ScreenMode.Diagnostics) return;
            if (_state == null)
            {
                ShowError("诊断不可用", "后台守护服务未运行，无法执行自检。\r\n请先安装并启动守护服务。\r\n\r\n服务状态：" + _serviceStatus);
                return;
            }
            _screen = ScreenMode.Diagnostics;
            _diagChecks = null;
            _diagError = "";
            _diagMessage = "";
            _diagLoading = false;
            _hover = HitArea.None;
            _pressed = HitArea.None;
            Invalidate();
            LoadDiagnosticsChecks();
        }

        private void LeaveDiagnostics()
        {
            if (_screen != ScreenMode.Diagnostics) return;
            _screen = _state != null ? ScreenMode.Dashboard : ScreenMode.Setup;
            _diagLoading = false;
            _diagError = "";
            _diagMessage = "";
            _diagChecks = null;
            _hover = HitArea.None;
            _pressed = HitArea.None;
            Invalidate();
        }

        private void LoadDiagnosticsChecks()
        {
            if (_closing || _diagLoading) return;
            _diagLoading = true;
            _diagError = "";
            _diagMessage = "";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse response = null;
                try { response = ServiceClient.SelfTest(out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    response = new PipeResponse();
                    response.Error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnDiagnosticsLoaded(response, connected); }));
                }
                catch { _diagLoading = false; }
            });
        }

        private void OnDiagnosticsLoaded(PipeResponse response, bool connected)
        {
            if (_closing) return;
            _diagLoading = false;
            if (_screen != ScreenMode.Diagnostics) return;
            if (!connected || response == null)
            {
                _diagError = "无法连接后台守护服务" + (response != null && !string.IsNullOrEmpty(response.Error) ? "：" + response.Error : "");
                Invalidate();
                return;
            }
            if (response.Checks != null)
            {
                _diagChecks = response.Checks;
                _diagError = "";
            }
            else
            {
                _diagError = string.IsNullOrEmpty(response.Error) ? "后台服务没有返回诊断结果" : response.Error;
            }
            if (response.State != null) AdoptState(response.State, false);
            Invalidate();
        }

        private void ReapplyFromDiagnostics()
        {
            if (_busy || _diagLoading || _screen != ScreenMode.Diagnostics || _state == null) return;
            _busy = true;
            _busyAction = "diag";
            _diagMessage = "正在重新应用设定值…";
            _hover = HitArea.None;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                PipeResponse apply = null;
                try { apply = ServiceClient.Reapply(out connected); }
                catch (Exception ex)
                {
                    connected = false;
                    apply = new PipeResponse();
                    apply.Error = ex.Message;
                }

                CheckItem[] checks = null;
                bool testConnected = false;
                PipeResponse test = null;
                string testError = "";
                if (connected)
                {
                    try { test = ServiceClient.SelfTest(out testConnected); }
                    catch (Exception ex) { testConnected = false; testError = ex.Message; }
                    if (testConnected && test != null && test.Checks != null) checks = test.Checks;
                    else if (test != null && !string.IsNullOrEmpty(test.Error)) testError = test.Error;
                }

                try
                {
                    BeginInvoke(new Action(delegate { OnReapplyFromDiagnosticsDone(connected, apply, checks, testConnected, test, testError); }));
                }
                catch { _busy = false; _busyAction = ""; }
            });
        }

        private void OnReapplyFromDiagnosticsDone(bool connected, PipeResponse apply, CheckItem[] checks,
            bool testConnected, PipeResponse test, string testError)
        {
            if (_closing) return;
            _busy = false;
            _busyAction = "";
            if (_screen != ScreenMode.Diagnostics) return;
            if (!connected || apply == null)
            {
                _diagMessage = "重新应用失败：后台服务未连接";
                _diagError = "与后台守护服务的连接已中断";
                if (apply != null && !string.IsNullOrEmpty(apply.Error)) _diagMessage = "重新应用失败：" + apply.Error;
                Invalidate();
                return;
            }
            if (apply.State != null) AdoptState(apply.State, false);
            if (apply.Ok)
            {
                _diagMessage = "已重新应用：" + Protocol.PercentLabel(_state != null ? _state.DesiredPercent : 0);
            }
            else
            {
                _diagMessage = "重新应用失败：" + (string.IsNullOrEmpty(apply.Error) ? "未知错误" : apply.Error);
                RestoreWindowIfMinimized();
                ShowError("重新应用失败", _diagMessage);
            }
            if (checks != null)
            {
                _diagChecks = checks;
                _diagError = "";
            }
            else
            {
                _diagError = string.IsNullOrEmpty(testError) ? "无法刷新诊断结果" : testError;
            }
            if (test != null && test.State != null) AdoptState(test.State, false);
            Invalidate();
        }

        private void OpenLogFolder()
        {
            try
            {
                Paths.EnsureDataDir();
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
            }
            catch (Exception ex)
            {
                ShowError("无法打开日志目录", "请手动打开：" + Paths.DataDir + "\r\n" + ex.Message);
            }
        }

        private void OpenInstallFolder()
        {
            try
            {
                if (Directory.Exists(Paths.InstallDir))
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.InstallDir + "\"");
                else
                    ShowError("安装目录不存在", "未找到安装目录：" + Paths.InstallDir + "\r\n如使用绿色版，请直接打开程序所在目录。");
            }
            catch (Exception ex)
            {
                ShowError("无法打开安装目录", "请手动打开：" + Paths.InstallDir + "\r\n" + ex.Message);
            }
        }

        // ------------------------------------------------------------------ input

        private bool InBaseRect(float x, float y, RectangleF rect)
        {
            float rx = rect.X / _scale;
            float ry = rect.Y / _scale;
            float rw = rect.Width / _scale;
            float rh = rect.Height / _scale;
            return x >= rx && x <= rx + rw && y >= ry && y <= ry + rh;
        }

        private HitArea HitTest(Point p)
        {
            if (_scale <= 0f) return HitArea.None;
            float x = p.X / _scale;
            float y = p.Y / _scale;

            // Windows 11 caption buttons (46x32 logical, top right).
            if (InRect(x, y, FluentLayout.WindowWidth - 46f, 0f, 46f, 32f)) return HitArea.Close;
            if (InRect(x, y, FluentLayout.WindowWidth - 92f, 0f, 46f, 32f)) return HitArea.Minimize;
            if (y <= 40f) return HitArea.Titlebar;

            if (_screen == ScreenMode.Setup)
            {
                if (!_installing && InBaseRect(x, y, SetupInstallRect)) return HitArea.Install;
                if (!_installing && InBaseRect(x, y, SetupRetryRect)) return HitArea.Retry;
                return HitArea.None;
            }
            if (_screen == ScreenMode.Connecting) return HitArea.None;

            // Sidebar navigation
            if (_state != null && !_busy)
            {
                if (InBaseRect(x, y, NavBatteryRect)) return HitArea.NavBattery;
                if (InBaseRect(x, y, NavPerformanceRect)) return HitArea.NavPerformance;
                if (InBaseRect(x, y, NavDiagnosticsRect)) return HitArea.NavDiagnostics;
                if (InBaseRect(x, y, NavAboutRect)) return HitArea.NavAbout;
            }

            if (_screen == ScreenMode.Performance && _state != null && !_busy && _state.PerfOk)
            {
                int[] menu = GetPerfMenuModes();
                for (int i = 0; i < menu.Length; i++)
                {
                    if (InBaseRect(x, y, GetPerfRect(i))) return PerfHitFor(menu[i]);
                }
            }
            if (_screen == ScreenMode.Dashboard && _state != null && !_busy)
            {
                for (int i = 0; i < TilePercents.Length; i++)
                {
                    if (InBaseRect(x, y, GetPresetRect(i))) return PresetHitFor(TilePercents[i]);
                }
                if (CanApply() && InBaseRect(x, y, ApplyButtonRect)) return HitArea.Apply;
                if (InBaseRect(x, y, GuardToggleHitRect)) return HitArea.GuardToggle;
            }
            else if (_screen == ScreenMode.Diagnostics)
            {
                if (InBaseRect(x, y, DiagLogRect)) return HitArea.DiagLog;
                if (!_diagLoading && InBaseRect(x, y, DiagRetestRect)) return HitArea.DiagRetest;
                if (!_diagLoading && !_busy && InBaseRect(x, y, DiagReapplyRect)) return HitArea.DiagReapply;
            }
            else if (_screen == ScreenMode.About)
            {
                if (InBaseRect(x, y, AboutLogRect)) return HitArea.AboutLog;
                if (InBaseRect(x, y, AboutInstallRect)) return HitArea.AboutInstall;
            }
            return HitArea.None;
        }

        private static bool InRect(float x, float y, float rx, float ry, float rw, float rh)
        {
            return x >= rx && x <= rx + rw && y >= ry && y <= ry + rh;
        }

        private HitArea PresetHitFor(int pct)
        {
            switch (pct)
            {
                case 40: return HitArea.Preset40;
                case 50: return HitArea.Preset50;
                case 60: return HitArea.Preset60;
                case 70: return HitArea.Preset70;
                case 80: return HitArea.Preset80;
                case 100: return HitArea.Preset100;
                default: return HitArea.None;
            }
        }

        /// <summary>
        /// Mirrors Xiaomi PC Manager's mode offer by power context (the firmware accepts
        /// more codes, but the product only offers these three in each situation):
        ///   battery:            Smart / Fast / Eco
        ///   AC, non-140W (100W PD): Quiet / Smart / Fast
        ///   AC, 140W adapter:   Quiet / Smart / Beast
        /// </summary>
        private int[] GetPerfMenuModes()
        {
            if (_state == null) return new int[0];
            if (!_state.PowerOnline) return new int[] { PerfModes.Smart, PerfModes.Fast, PerfModes.Eco };
            if (_state.Charger140) return new int[] { PerfModes.Quiet, PerfModes.Smart, PerfModes.Beast };
            return new int[] { PerfModes.Quiet, PerfModes.Smart, PerfModes.Fast };
        }

        private string GetPerfContextText()
        {
            if (_state == null) return "";
            if (!_state.PowerOnline) return "电池供电";
            return _state.Charger140 ? "已接通 140W 适配器" : "已接通非 140W 适配器（如 100W PD）";
        }

        private HitArea PerfHitFor(int mode)
        {
            switch (mode)
            {
                case PerfModes.Eco: return HitArea.PerfEco;
                case PerfModes.Quiet: return HitArea.PerfQuiet;
                case PerfModes.Smart: return HitArea.PerfSmart;
                case PerfModes.Fast: return HitArea.PerfFast;
                case PerfModes.Beast: return HitArea.PerfBeast;
                default: return HitArea.None;
            }
        }

        private int PerfFor(HitArea area)
        {
            switch (area)
            {
                case HitArea.PerfEco: return PerfModes.Eco;
                case HitArea.PerfQuiet: return PerfModes.Quiet;
                case HitArea.PerfSmart: return PerfModes.Smart;
                case HitArea.PerfFast: return PerfModes.Fast;
                case HitArea.PerfBeast: return PerfModes.Beast;
                default: return -1;
            }
        }

        private int PresetFor(HitArea area)
        {
            switch (area)
            {
                case HitArea.Preset40: return 40;
                case HitArea.Preset50: return 50;
                case HitArea.Preset60: return 60;
                case HitArea.Preset70: return 70;
                case HitArea.Preset80: return 80;
                case HitArea.Preset100: return 100;
                default: return -1;
            }
        }

        private void HandleClick(HitArea hit)
        {
            switch (hit)
            {
                case HitArea.Close: Close(); break;
                case HitArea.Minimize: WindowState = FormWindowState.Minimized; break;
                case HitArea.Preset40:
                case HitArea.Preset50:
                case HitArea.Preset60:
                case HitArea.Preset70:
                case HitArea.Preset80:
                case HitArea.Preset100:
                    SelectPercent(PresetFor(hit));
                    break;
                case HitArea.Apply: ApplySelected(); break;
                case HitArea.GuardToggle: ToggleAutoApply(); break;
                case HitArea.Install: InstallService(); break;
                case HitArea.Retry: RetryConnect(); break;
                case HitArea.NavBattery: Navigate(ScreenMode.Dashboard); break;
                case HitArea.NavPerformance: Navigate(ScreenMode.Performance); break;
                case HitArea.NavDiagnostics: Navigate(ScreenMode.Diagnostics); break;
                case HitArea.NavAbout: Navigate(ScreenMode.About); break;
                case HitArea.PerfEco:
                case HitArea.PerfQuiet:
                case HitArea.PerfSmart:
                case HitArea.PerfFast:
                case HitArea.PerfBeast:
                    SelectPerformanceMode(PerfFor(hit));
                    break;
                case HitArea.DiagLog: OpenLogFolder(); break;
                case HitArea.DiagRetest: LoadDiagnosticsChecks(); break;
                case HitArea.DiagReapply: ReapplyFromDiagnostics(); break;
                case HitArea.AboutLog: OpenLogFolder(); break;
                case HitArea.AboutInstall: OpenInstallFolder(); break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HitArea hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = (hit != HitArea.None && hit != HitArea.Titlebar) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != HitArea.None)
            {
                _hover = HitArea.None;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            HitArea hit = HitTest(e.Location);
            if (hit == HitArea.Titlebar)
            {
                _pressed = HitArea.None;
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, (IntPtr)0x0002, IntPtr.Zero);
                return;
            }
            if (hit != HitArea.None)
            {
                _pressed = hit;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            HitArea pressed = _pressed;
            HitArea hit = HitTest(e.Location);
            _pressed = HitArea.None;
            if (pressed != HitArea.None && pressed == hit)
            {
                HandleClick(pressed);
            }
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys modifiers = keyData & Keys.Modifiers;

            if (_screen == ScreenMode.Diagnostics)
            {
                if (key == Keys.Escape) { Navigate(ScreenMode.Dashboard); return true; }
                if (key == Keys.F5 && !_diagLoading) { LoadDiagnosticsChecks(); return true; }
                if (key == Keys.F1) { Navigate(ScreenMode.Dashboard); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (_screen == ScreenMode.About)
            {
                if (key == Keys.Escape || key == Keys.F1) { Navigate(ScreenMode.Dashboard); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (_screen == ScreenMode.Setup)
            {
                if (key == Keys.Enter && !_installing) { InstallService(); return true; }
                if (key == Keys.F5) { RetryConnect(); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (key == Keys.F1) { Navigate(ScreenMode.Diagnostics); return true; }
            if (_screen == ScreenMode.Performance)
            {
                if (key == Keys.Escape) { Navigate(ScreenMode.Dashboard); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (_screen != ScreenMode.Dashboard || modifiers != Keys.None) return base.ProcessCmdKey(ref msg, keyData);

            int index = Array.IndexOf(TilePercents, _selectedPercent);
            if (key == Keys.Left)
            {
                index = index <= 0 ? TilePercents.Length - 1 : index - 1;
                SelectPercent(TilePercents[index]);
                return true;
            }
            if (key == Keys.Right)
            {
                index = (index < 0 || index >= TilePercents.Length - 1) ? 0 : index + 1;
                SelectPercent(TilePercents[index]);
                return true;
            }
            if (key >= Keys.D1 && key <= Keys.D6)
            {
                int idx = key - Keys.D1;
                SelectPercent(TilePercents[idx]);
                return true;
            }
            if (key == Keys.Enter || key == Keys.Space)
            {
                if (CanApply()) ApplySelected();
                return true;
            }
            if (key == Keys.G) { ToggleAutoApply(); return true; }
            if (key == Keys.F5) { StartStatusRequest(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }

    /// <summary>Logical (96 DPI) layout constants shared by hit-testing and painting.</summary>
    internal static class FluentLayout
    {
        public const float WindowWidth = 1040f;
        public const float WindowHeight = 700f;
        public const float SidebarWidth = 224f;
        public const float ContentX = 252f;
        public const float ContentWidth = 760f;
        public const float ContentTop = 128f;
        public const float NavTop = 80f;
        public const float NavHeight = 40f;
        public const float NavGap = 4f;
    }
}
