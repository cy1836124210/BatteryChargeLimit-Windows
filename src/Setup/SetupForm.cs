using System;
using System.Collections.Generic;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BatteryChargeLimit.Core;
using BatteryChargeLimit.Ui;

namespace BatteryChargeLimit.Setup
{
    internal sealed class SetupForm : Form
    {
        private const float W = 620f;
        private const float H = 440f;

        private enum Page { Welcome, License, Options, Working, Done, Error }
        private enum Area { None, Titlebar, Close, Primary, Secondary, CheckLaunch, CheckRemoveData, CheckAccept, CheckDesktop, CheckStartMenu, Retry, Browse }

        private readonly bool _uninstall;
        private readonly float _scale;
        private readonly FluentFonts _fonts;
        private Bitmap _logo;
        private Icon _windowIcon;
        private readonly bool _wasInstalled;
        private readonly string _installedVersion;

        private Page _page = Page.Welcome;
        private bool _working = false;
        private bool _installOk = false;
        private int _progress = 0;
        private string _progressText = "";
        private string _error = "";
        private bool _finished = false;
        private bool _launchAfter = true;
        private bool _removeData = false;
        private bool _accepted = false;
        private bool _createDesktop = true;
        private bool _createStartMenu = true;
        private string _installPath = "";
        private TextBox _pathBox;
        private bool _syncingPath = false;

        private Area _hover = Area.None;
        private Area _pressed = Area.None;
        private float _spin = 0f;
        private System.Windows.Forms.Timer _animTimer;

        public int ExitCode { get; private set; }

        public SetupForm(bool uninstall)
        {
            _uninstall = uninstall;
            ExitCode = 0;
            _wasInstalled = SetupEngine.IsInstalled();
            _installedVersion = SetupEngine.GetInstalledVersion();
            if (string.IsNullOrEmpty(_installedVersion)) _installedVersion = "未知版本";
            // Existing users have already accepted the licence in the previous version.
            _accepted = _wasInstalled;
            _installPath = uninstall ? SetupEngine.ResolveUninstallDir(null) : SetupEngine.ResolveInstallDir(null);

            Text = (uninstall ? "卸载 " : "安装 ") + AppInfo.ProductName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = FluentColors.WindowBackground;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            float dpiScale = 1f;
            try { using (Graphics g = CreateGraphics()) dpiScale = Math.Max(1f, g.DpiX / 96f); } catch { }
            float fit = Math.Min((wa.Width - 48f) / W, (wa.Height - 48f) / H);
            float scale = Math.Min(dpiScale, fit);
            if (scale < 0.60f) scale = 0.60f;
            if (scale > 2.5f) scale = 2.5f;
            _scale = scale;
            _fonts = new FluentFonts(_scale);
            LoadArtwork();
            ClientSize = new Size((int)Math.Round(W * _scale), (int)Math.Round(H * _scale));
            int left = wa.Left + (wa.Width - Width) / 2;
            int top = wa.Top + (wa.Height - Height) / 2;
            Location = new Point(Math.Max(wa.Left, left), Math.Max(wa.Top, top));

            _pathBox = new TextBox();
            _pathBox.BorderStyle = BorderStyle.None;
            _pathBox.AutoSize = false;
            _pathBox.Font = _fonts.Ui(11.6f, FontStyle.Regular);
            _pathBox.BackColor = Color.White;
            _pathBox.ForeColor = FluentColors.TextPrimary;
            _pathBox.MaxLength = 260;
            _pathBox.Text = _installPath;
            _pathBox.Visible = false;
            _pathBox.TabStop = true;
            _pathBox.TextChanged += delegate
            {
                if (!_syncingPath) _installPath = _pathBox.Text;
            };
            _pathBox.GotFocus += delegate { Invalidate(); };
            _pathBox.LostFocus += delegate { Invalidate(); };
            Controls.Add(_pathBox);
        }

        private void LoadArtwork()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("BatteryChargeLimit.app.ico"))
                {
                    if (s != null)
                    {
                        _windowIcon = new Icon(s);
                        Icon = _windowIcon;
                    }
                }
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("BatteryChargeLimit.app.ico"))
                {
                    if (s != null)
                    {
                        using (Icon tmp = new Icon(s, new Size(128, 128)))
                        {
                            _logo = tmp.ToBitmap();
                        }
                    }
                }
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int corner = 2;
                DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
                int dark = 0;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 65;
            _animTimer.Tick += delegate
            {
                if (_working || _page == Page.Working)
                {
                    _spin = (_spin + 17f) % 360f;
                    Invalidate();
                }
            };
            _animTimer.Start();
            PositionPathBox();
            SyncPathBox();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                if (_animTimer != null) { _animTimer.Stop(); _animTimer.Dispose(); _animTimer = null; }
                if (_logo != null) { _logo.Dispose(); _logo = null; }
                if (_windowIcon != null) { _windowIcon.Dispose(); _windowIcon = null; }
                _fonts.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ------------------------------------------------------------------ operations

        private void StartWork()
        {
            if (_working) return;
            if (!_uninstall)
            {
                string normalized;
                string pathError;
                if (!SetupEngine.ValidateInstallDir(_installPath, out normalized, out pathError))
                {
                    _pathBox.Focus();
                    _pathBox.SelectAll();
                    MessageBox.Show(this, pathError, "安装位置无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetInstallPath(normalized);
            }
            _working = true;
            _page = Page.Working;
            _progress = 0;
            _progressText = _uninstall ? "准备卸载…" : "准备安装…";
            _error = "";
            _hover = Area.None;
            _pressed = Area.None;
            SyncPathBox();
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok;
                string error;
                try
                {
                    if (_uninstall) ok = SetupEngine.Uninstall(_removeData, _installPath, ReportProgress, out error);
                    else ok = SetupEngine.Install(_createDesktop, _createStartMenu, _installPath, ReportProgress, out error);
                }
                catch (Exception ex)
                {
                    ok = false;
                    error = ex.Message;
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnWorkFinished(ok, error); }));
                }
                catch { }
            });
        }

        private void ReportProgress(int percent, string text)
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    _progress = Math.Max(0, Math.Min(100, percent));
                    _progressText = text ?? "";
                    if (_page == Page.Working) Invalidate();
                }));
            }
            catch { }
        }

        private void OnWorkFinished(bool ok, string error)
        {
            if (IsDisposed || !IsHandleCreated) return;
            _working = false;
            _installOk = ok;
            if (ok)
            {
                _page = Page.Done;
                _progress = 100;
            }
            else
            {
                _error = string.IsNullOrEmpty(error) ? "未知错误" : error;
                _page = Page.Error;
            }
            SyncPathBox();
            Invalidate();
        }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            if (_uninstall)
            {
                ExitCode = _installOk ? 0 : 1;
            }
            else if (_installOk)
            {
                if (_launchAfter)
                {
                    try { SetupEngine.LaunchApp(_installPath); } catch { }
                }
                ExitCode = 0;
            }
            else
            {
                ExitCode = 1;
            }
            Close();
        }

        private void RequestClose()
        {
            if (_working || _page == Page.Working) return;
            _finished = true;
            ExitCode = (_page == Page.Error) ? 1 : 0;
            Close();
        }

        private void PositionPathBox()
        {
            if (_pathBox == null) return;
            _pathBox.Bounds = new Rectangle(
                (int)Math.Round(S(51f)), (int)Math.Round(S(164f)),
                (int)Math.Round(S(409f)), (int)Math.Round(S(24f)));
        }

        private void SetInstallPath(string path)
        {
            _installPath = path ?? "";
            if (_pathBox != null && !string.Equals(_pathBox.Text, _installPath, StringComparison.Ordinal))
            {
                _syncingPath = true;
                _pathBox.Text = _installPath;
                _syncingPath = false;
            }
        }

        private void SyncPathBox()
        {
            if (_pathBox == null) return;
            bool show = _page == Page.Options && !_working && !_uninstall;
            if (show)
            {
                PositionPathBox();
                if (!_pathBox.Focused) SetInstallPath(_installPath);
                if (!_pathBox.Visible) _pathBox.Visible = true;
            }
            else if (_pathBox.Visible)
            {
                _pathBox.Visible = false;
            }
        }

        // ------------------------------------------------------------------ painting

        private float S(float v) { return v * _scale; }
        private RectangleF R(float x, float y, float w, float h) { return new RectangleF(x * _scale, y * _scale, w * _scale, h * _scale); }

        private RectangleF PrimaryRect { get { return R(488f, 390f, 112f, 34f); } }
        private RectangleF SecondaryRect { get { return R(386f, 390f, 92f, 34f); } }
        private RectangleF LaunchCheckRect { get { return R(36f, 270f, 260f, 32f); } }
        private RectangleF RemoveDataCheckRect { get { return R(36f, 250f, 548f, 32f); } }
        private RectangleF AcceptCheckRect { get { return R(36f, 308f, 548f, 32f); } }
        private RectangleF DesktopCheckRect { get { return R(36f, 220f, 548f, 34f); } }
        private RectangleF StartMenuCheckRect { get { return R(36f, 254f, 548f, 34f); } }
        private RectangleF BrowseRect { get { return R(480f, 158f, 100f, 34f); } }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height),
                Color.FromArgb(246, 246, 246), Color.FromArgb(240, 240, 240), 45f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            DrawTitleBar(g);
            DrawCard(g);
            switch (_page)
            {
                case Page.Welcome: DrawWelcome(g); break;
                case Page.License: DrawLicense(g); break;
                case Page.Options: DrawOptions(g); break;
                case Page.Working: DrawWorking(g); break;
                case Page.Done: DrawDone(g); break;
                case Page.Error: DrawError(g); break;
            }
            FluentGfx.StrokeRounded(g, new RectangleF(0.5f * _scale, 0.5f * _scale, ClientSize.Width - _scale, ClientSize.Height - _scale),
                8f * _scale, Color.FromArgb(214, 214, 214), Math.Max(1f, _scale));
        }

        private void DrawTitleBar(Graphics g)
        {
            DrawLogo(g, R(16f, 9f, 22f, 22f));
            FluentGfx.TextLeft(g, (_uninstall ? "卸载 " : "安装 ") + AppInfo.ProductName, _fonts.Ui(12.2f, FontStyle.Bold),
                FluentColors.TextPrimary, S(46f), S(6f), S(380f), S(28f));

            bool hover = _hover == Area.Close;
            bool pressed = hover && _pressed == Area.Close;
            if (hover)
            {
                FluentGfx.FillRounded(g, R(W - 46f + 2f, 2f, 42f, 28f), S(4f),
                    pressed ? Color.FromArgb(173, 38, 25) : FluentColors.CloseHover);
            }
            FluentIcons.Close(g, S(W - 23f), S(16f), S(12f), hover ? Color.White : FluentColors.TextPrimary, S(1.1f));
        }

        private void DrawCard(Graphics g)
        {
            RectangleF card = R(20f, 44f, 580f, 338f);
            FluentGfx.DrawCard(g, card, _scale, true);
        }

        private void DrawHeader(Graphics g, string title, string subtitle, string iconKind)
        {
            if (iconKind == "logo")
            {
                DrawLogo(g, R(40f, 60f, 46f, 46f));
                FluentGfx.TextLeft(g, title, _fonts.Ui(21f, FontStyle.Bold), FluentColors.TextPrimary, S(102f), S(54f), S(460f), S(34f));
                FluentGfx.TextLeft(g, subtitle, _fonts.Ui(11.6f, FontStyle.Regular), FluentColors.TextSecondary, S(102f), S(88f), S(470f), S(20f));
            }
            else
            {
                FluentIcons.StatusCircle(g, S(64f), S(84f), S(44f), iconKind);
                FluentGfx.TextLeft(g, title, _fonts.Ui(21f, FontStyle.Bold), FluentColors.TextPrimary, S(102f), S(54f), S(460f), S(34f));
                FluentGfx.TextLeft(g, subtitle, _fonts.Ui(11.6f, FontStyle.Regular), FluentColors.TextSecondary, S(102f), S(88f), S(470f), S(20f));
            }
            using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale)))
            {
                g.DrawLine(sep, S(40f), S(124f), S(580f), S(124f));
            }
        }

        private void DrawWelcome(Graphics g)
        {
            if (_uninstall)
            {
                DrawHeader(g, "卸载 " + AppInfo.ProductName, "移除后台守护服务、程序文件与快捷方式。", "logo");
                DrawFeature(g, 136f, "停止并移除后台守护服务 BatteryChargeLimitGuard");
                DrawFeature(g, 160f, "删除程序文件与桌面、开始菜单快捷方式");
                DrawFeature(g, 184f, "从 Windows“应用”列表中移除本程序");

                bool hover = _hover == Area.CheckRemoveData;
                DrawCheckBox(g, 46f, 230f, _removeData, hover);
                FluentGfx.TextLeft(g, "同时删除设置与日志（C:\\ProgramData\\BatteryChargeLimit）", _fonts.Ui(11.3f, FontStyle.Regular),
                    FluentColors.TextPrimary, S(76f), S(223f), S(500f), S(32f));

                RectangleF uninstallInfo = R(40f, 270f, 540f, 96f);
                FluentGfx.DrawInfoBar(g, uninstallInfo, _scale);
                FluentIcons.Info(g, S(58f), S(288f), S(18f), FluentColors.Accent, S(1.5f));
                FluentGfx.TextLeft(g, "固件会保留当前充电上限，卸载后不再自动恢复。", _fonts.Ui(11.1f, FontStyle.Regular),
                    Color.FromArgb(64, 64, 64), S(76f), S(277f), S(490f), S(20f));
                FluentGfx.TextLeft(g, "如需恢复充满，请先在应用中把上限设为“不限制”。", _fonts.Ui(11.1f, FontStyle.Regular),
                    Color.FromArgb(64, 64, 64), S(76f), S(300f), S(490f), S(20f));

                DrawButton(g, PrimaryRect, "卸载", true, Area.Primary);
                DrawButton(g, SecondaryRect, "取消", false, Area.Secondary);
                return;
            }

            DrawHeader(g, "安装 " + AppInfo.ProductName, "版本 " + AppInfo.Version + " · Windows 充电上限与后台守护", "logo");
            FluentGfx.TextLeft(g, "安装后，这台电脑将获得六档充电上限、固件回读校验和后台自动守护。", _fonts.Ui(11.7f, FontStyle.Regular),
                FluentColors.TextSecondary, S(40f), S(132f), S(540f), S(20f));
            DrawFeature(g, 160f, "六档充电上限（40 / 50 / 60 / 70 / 80 / 100%）与固件回读校验");
            DrawFeature(g, 184f, "自动守护：开机、唤醒或电源切换后自动恢复设定值");
            DrawFeature(g, 208f, "可自选安装目录，并注册后台守护服务");
            DrawFeature(g, 232f, "创建桌面与开始菜单快捷方式，支持从“应用”中卸载");
            FluentGfx.TextLeft(g, "安装程序需要管理员权限，仅用于写入系统服务与快捷方式。", _fonts.Ui(10.9f, FontStyle.Regular),
                FluentColors.TextTertiary, S(68f), S(256f), S(510f), S(18f));

            RectangleF installInfo = R(40f, 280f, 540f, 86f);
            FluentGfx.DrawInfoBar(g, installInfo, _scale);
            FluentIcons.Info(g, S(58f), S(298f), S(18f), FluentColors.Accent, S(1.5f));
            string infoLine1 = _wasInstalled
                ? "检测到已安装版本 " + _installedVersion + "，将更新程序。"
                : "首次安装默认充电上限为 80%。";
            string infoLine2 = _wasInstalled
                ? "现有设置、日志与后台守护服务会被保留。"
                : "安装会创建桌面和开始菜单快捷方式，并注册后台守护服务。";
            FluentGfx.TextLeft(g, infoLine1, _fonts.Ui(11.2f, FontStyle.Regular), Color.FromArgb(64, 64, 64),
                S(76f), S(288f), S(490f), S(20f));
            FluentGfx.TextLeft(g, infoLine2, _fonts.Ui(11.2f, FontStyle.Regular), Color.FromArgb(64, 64, 64),
                S(76f), S(311f), S(490f), S(20f));

            DrawButton(g, PrimaryRect, "下一步", true, Area.Primary);
            DrawButton(g, SecondaryRect, "取消", false, Area.Secondary);
        }

        private void DrawLicense(Graphics g)
        {
            DrawHeader(g, "许可协议", "请阅读以下条款；接受后才能继续安装。", "logo");
            FluentGfx.TextLeft(g, "非商业许可协议 (NCL-1.0)", _fonts.Display(17f, FontStyle.Bold), FluentColors.TextPrimary,
                S(40f), S(138f), S(540f), S(26f));
            FluentGfx.TextLeft(g, "Copyright (c) 2026 Battery Charge Limit contributors", _fonts.Text(11.2f, FontStyle.Regular),
                FluentColors.TextSecondary, S(40f), S(164f), S(540f), S(20f));

            RectangleF box = R(40f, 192f, 540f, 104f);
            FluentGfx.FillRounded(g, box, S(6f), FluentColors.SidebarBackground);
            FluentGfx.StrokeRounded(g, RectangleF.Inflate(box, -0.5f * _scale, -0.5f * _scale), S(6f), FluentColors.Divider, Math.Max(1f, _scale));
            FluentGfx.TextLeft(g, "允许：个人学习、研究、非商业使用、复制、修改与分发本软件。", _fonts.Ui(11.2f, FontStyle.Regular),
                FluentColors.TextPrimary, S(54f), S(202f), S(514f), S(20f));
            FluentGfx.TextLeft(g, "禁止：任何商业用途（销售、付费分发、商用集成、企业商业部署），需书面授权。", _fonts.Ui(11.2f, FontStyle.Regular),
                FluentColors.TextPrimary, S(54f), S(225f), S(514f), S(20f));
            FluentGfx.TextLeft(g, "免责：按“现状”提供，无担保；直接写入固件存在硬件与保修风险，", _fonts.Ui(11.2f, FontStyle.Regular),
                FluentColors.TextPrimary, S(54f), S(248f), S(514f), S(20f));
            FluentGfx.TextLeft(g, "使用者自行承担全部责任，详见 DISCLAIMER.md。", _fonts.Ui(11.2f, FontStyle.Regular),
                FluentColors.TextPrimary, S(54f), S(268f), S(514f), S(20f));

            FluentGfx.TextLeft(g, "完整许可条款与免责声明随程序安装到 LICENSE 与 DISCLAIMER.md。", _fonts.Ui(10.9f, FontStyle.Regular),
                FluentColors.TextTertiary, S(40f), S(300f), S(540f), S(18f));

            bool hover = _hover == Area.CheckAccept;
            DrawCheckBox(g, 46f, 322f, _accepted, hover);
            FluentGfx.TextLeft(g, "我接受非商业许可协议并已知悉免责声明", _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary,
                S(76f), S(315f), S(480f), S(32f));

            DrawButton(g, PrimaryRect, "下一步", true, Area.Primary, _accepted);
            DrawButton(g, SecondaryRect, "上一步", false, Area.Secondary);
        }

        private void DrawOptions(Graphics g)
        {
            DrawHeader(g, "安装选项", "确认安装位置并选择要创建的快捷方式。", "logo");
            FluentGfx.TextLeft(g, "安装位置", _fonts.Ui(11.2f, FontStyle.Regular), FluentColors.TextSecondary, S(40f), S(136f), S(160f), S(20f));

            RectangleF field = R(40f, 158f, 430f, 34f);
            FluentGfx.FillRounded(g, field, S(4f), Color.White);
            FluentGfx.StrokeRounded(g, field, S(4f),
                _pathBox != null && _pathBox.Focused ? FluentColors.Accent : FluentColors.ControlBorder,
                Math.Max(1f, _scale));
            if (_pathBox == null || !_pathBox.Visible)
            {
                // Fallback when the native edit control is not shown.
                FluentGfx.TextLeft(g, _installPath, _fonts.Ui(11.6f, FontStyle.Regular), FluentColors.TextPrimary,
                    S(51f), S(164f), S(409f), S(24f));
            }
            DrawButton(g, BrowseRect, "浏览…", false, Area.Browse);
            FluentGfx.TextLeft(g, "可直接编辑路径或点“浏览…”选择文件夹，所需空间约 4 MB。", _fonts.Ui(10.9f, FontStyle.Regular),
                FluentColors.TextTertiary, S(40f), S(184f), S(540f), S(18f));

            bool hoverDesktop = _hover == Area.CheckDesktop;
            DrawCheckBox(g, 46f, 228f, _createDesktop, hoverDesktop);
            FluentGfx.TextLeft(g, "创建桌面快捷方式", _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextPrimary,
                S(76f), S(221f), S(480f), S(32f));
            bool hoverStart = _hover == Area.CheckStartMenu;
            DrawCheckBox(g, 46f, 262f, _createStartMenu, hoverStart);
            FluentGfx.TextLeft(g, "创建开始菜单快捷方式", _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextPrimary,
                S(76f), S(255f), S(480f), S(32f));

            RectangleF infoBar = R(40f, 296f, 540f, 62f);
            FluentGfx.DrawInfoBar(g, infoBar, _scale);
            FluentIcons.Info(g, S(58f), S(310f), S(18f), FluentColors.Accent, S(1.5f));
            string line1 = _wasInstalled
                ? "检测到已安装 " + _installedVersion + "，确认位置后点击“更新”。"
                : "首次安装默认充电上限为 80%，可在应用中随时更改。";
            FluentGfx.TextLeft(g, line1, _fonts.Ui(11.1f, FontStyle.Regular), Color.FromArgb(64, 64, 64),
                S(76f), S(300f), S(490f), S(20f));
            FluentGfx.TextLeft(g, "更改目录会迁移本软件；卸载只删除本软件文件，不删除其它内容。", _fonts.Ui(11.1f, FontStyle.Regular),
                Color.FromArgb(64, 64, 64), S(76f), S(322f), S(490f), S(20f));

            DrawButton(g, PrimaryRect, _wasInstalled ? "更新" : "安装", true, Area.Primary);
            DrawButton(g, SecondaryRect, "上一步", false, Area.Secondary);
        }

        private void DrawFeature(Graphics g, float y, string text)
        {
            FluentIcons.StatusCircle(g, S(48f), S(y + 11f), S(16f), "ok");
            FluentGfx.TextLeft(g, text, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, S(68f), S(y), S(520f), S(24f));
        }

        private void DrawWorking(Graphics g)
        {
            string title = _uninstall ? "正在卸载 " + AppInfo.ProductName : "正在安装 " + AppInfo.ProductName;
            string subtitle = _uninstall ? "正在移除后台守护服务、程序文件与快捷方式。" : "正在释放程序、注册守护服务并创建快捷方式。";
            DrawHeader(g, title, subtitle, "logo");

            FluentIcons.Spinner(g, S(54f), S(174f), S(10f), _spin, FluentColors.Accent, S(2.2f));
            FluentGfx.TextLeft(g, _progressText, _fonts.Ui(13f, FontStyle.Bold), FluentColors.TextPrimary, S(76f), S(158f), S(500f), S(32f));
            FluentGfx.TextLeft(g, "请稍候，不要关闭此窗口。", _fonts.Ui(11.3f, FontStyle.Regular), FluentColors.TextSecondary, S(40f), S(206f), S(520f), S(20f));

            RectangleF bar = R(40f, 252f, 540f, 5f);
            FluentGfx.FillRounded(g, bar, S(2.5f), FluentColors.Divider);
            if (_progress > 0)
            {
                float width = Math.Max(bar.Height, bar.Width * _progress / 100f);
                FluentGfx.FillRounded(g, new RectangleF(bar.X, bar.Y, width, bar.Height), S(2.5f), FluentColors.Accent);
            }
            FluentGfx.TextRight(g, _progress + "%", _fonts.Ui(11.2f, FontStyle.Regular), FluentColors.TextSecondary, S(40f), S(266f), S(540f), S(20f));

            FluentGfx.TextLeft(g, "日志位置：" + SetupEngine.SetupLogPath, _fonts.Ui(10.5f, FontStyle.Regular), FluentColors.TextTertiary,
                S(40f), S(342f), S(540f), S(18f));
        }

        private void DrawDone(Graphics g)
        {
            if (_uninstall)
            {
                DrawHeader(g, "卸载完成", "后台守护服务、程序文件与快捷方式已移除。", "ok");
                FluentGfx.TextLeft(g, "设置与日志：" + (_removeData ? "已删除" : "已保留"), _fonts.Ui(12.2f, FontStyle.Regular),
                    FluentColors.TextPrimary, S(40f), S(148f), S(540f), S(24f));
                if (!_removeData)
                {
                    FluentGfx.TextLeft(g, Paths.DataDir, _fonts.Ui(11.2f, FontStyle.Regular), FluentColors.TextSecondary,
                        S(40f), S(174f), S(540f), S(20f));
                }
                FluentGfx.TextLeft(g, "固件会保留当前充电上限，不再自动重新应用。", _fonts.Ui(12.2f, FontStyle.Regular),
                    FluentColors.TextPrimary, S(40f), S(214f), S(540f), S(24f));
                FluentGfx.TextLeft(g, "如需恢复充满，请重新安装后在应用中选择“不限制”，或使用小米电脑管家。", _fonts.Ui(11.2f, FontStyle.Regular),
                    FluentColors.TextSecondary, S(40f), S(240f), S(540f), S(20f));
            }
            else
            {
                DrawHeader(g, "安装完成", AppInfo.ProductName + " " + AppInfo.Version + " 已安装，后台守护服务正在运行。", "ok");
                FluentGfx.TextLeft(g, "程序位置：" + _installPath, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary,
                    S(40f), S(144f), S(540f), S(22f));
                string shortcutText;
                if (_createDesktop && _createStartMenu) shortcutText = "桌面和开始菜单已创建“" + AppInfo.ProductName + "”快捷方式。";
                else if (_createDesktop) shortcutText = "桌面已创建“" + AppInfo.ProductName + "”快捷方式。";
                else if (_createStartMenu) shortcutText = "开始菜单已创建“" + AppInfo.ProductName + "”快捷方式。";
                else shortcutText = "未创建快捷方式（按所选选项）。";
                FluentGfx.TextLeft(g, shortcutText, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary,
                    S(40f), S(170f), S(540f), S(22f));
                FluentGfx.TextLeft(g, "首次安装默认充电上限为 80%，可在应用中随时更改。", _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextSecondary,
                    S(40f), S(196f), S(540f), S(22f));

                bool hover = _hover == Area.CheckLaunch;
                DrawCheckBox(g, 46f, 276f, _launchAfter, hover);
                FluentGfx.TextLeft(g, "启动 " + AppInfo.ProductName, _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextPrimary,
                    S(76f), S(269f), S(480f), S(32f));

                RectangleF doneInfo = R(40f, 316f, 540f, 40f);
                FluentGfx.DrawInfoBar(g, doneInfo, _scale);
                FluentIcons.Info(g, S(58f), S(336f), S(18f), FluentColors.Accent, S(1.5f));
                FluentGfx.TextLeft(g, "后台守护服务会开机自启；关闭界面不会停止守护。", _fonts.Ui(11.1f, FontStyle.Regular),
                    Color.FromArgb(64, 64, 64), S(76f), S(316f), S(492f), S(40f));
            }
            DrawButton(g, PrimaryRect, "完成", true, Area.Primary);
        }

        private void DrawError(Graphics g)
        {
            DrawHeader(g, _uninstall ? "卸载未完成" : "安装失败", "请查看下面的信息，问题解决后可以重试。", "fail");
            DrawWrapped(g, _error, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, 40f, 140f, 540f, 20f, 4);
            FluentGfx.TextLeft(g, "日志：" + SetupEngine.SetupLogPath, _fonts.Ui(10.6f, FontStyle.Regular), FluentColors.TextTertiary,
                S(40f), S(240f), S(540f), S(20f));
            if (_wasInstalled)
            {
                FluentGfx.TextLeft(g, "提示：如果旧版本的服务仍可运行，应用可能仍处于已安装状态，可修复后重试。", _fonts.Ui(11.1f, FontStyle.Regular),
                    FluentColors.TextSecondary, S(40f), S(268f), S(540f), S(20f));
            }
            DrawButton(g, PrimaryRect, "重试", true, Area.Retry);
            DrawButton(g, SecondaryRect, "关闭", false, Area.Secondary);
        }

        /// <summary>Very small word/character wrapper for error text (Chinese text has no spaces).</summary>
        private void DrawWrapped(Graphics g, string text, Font font, Color color, float x, float y, float width, float lineHeight, int maxLines)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int lineIndex = 0;
            foreach (string paragraph in paragraphs)
            {
                if (paragraph.Length == 0)
                {
                    lineIndex++;
                    continue;
                }
                StringBuilder line = new StringBuilder();
                for (int i = 0; i < paragraph.Length && lineIndex < maxLines; i++)
                {
                    char ch = paragraph[i];
                    line.Append(ch);
                    if (FluentGfx.Measure(g, line.ToString(), font) > S(width) && line.Length > 1)
                    {
                        line.Length--;
                        FluentGfx.TextLeft(g, line.ToString(), font, color, S(x), S(y + lineIndex * lineHeight), S(width), S(lineHeight));
                        line.Length = 0;
                        line.Append(ch);
                        lineIndex++;
                    }
                }
                if (lineIndex < maxLines && line.Length > 0)
                {
                    string shown = line.ToString();
                    if (FluentGfx.Measure(g, shown, font) > S(width)) shown = shown.Substring(0, Math.Max(0, shown.Length - 1)) + "…";
                    FluentGfx.TextLeft(g, shown, font, color, S(x), S(y + lineIndex * lineHeight), S(width), S(lineHeight));
                    lineIndex++;
                }
            }
        }

        private void DrawButton(Graphics g, RectangleF rect, string text, bool primary, Area area, bool enabled = true)
        {
            bool active = enabled && !_working;
            bool hovered = active && _hover == area;
            bool pressed = hovered && _pressed == area;
            FluentGfx.DrawButton(g, rect, text, _fonts.Ui(12.2f, FontStyle.Bold), active, primary, hovered, pressed, false, _spin, _scale);
        }

        private void DrawCheckBox(Graphics g, float x, float y, bool check, bool hover)
        {
            RectangleF box = R(x, y, 20f, 20f);
            float radius = S(4f);
            if (check)
            {
                FluentGfx.FillRounded(g, box, radius, hover ? FluentColors.AccentHover : FluentColors.Accent);
                FluentIcons.Check(g, box.X + box.Width / 2f, box.Y + box.Height / 2f, S(12f), FluentColors.AccentText, S(1.9f));
            }
            else
            {
                FluentGfx.FillRounded(g, box, radius, hover ? FluentColors.Hover : FluentColors.ControlFill);
                FluentGfx.StrokeRounded(g, box, radius, hover ? FluentColors.TextSecondary : FluentColors.ControlBorder, S(1.1f));
            }
        }

        private void DrawLogo(Graphics g, RectangleF rect)
        {
            if (_logo != null) { g.DrawImage(_logo, rect); return; }
            FluentGfx.FillRounded(g, rect, rect.Width * 0.26f, FluentColors.Accent);
            FluentIcons.Battery(g, rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, rect.Width * 0.62f, Color.White, Math.Max(1f, rect.Width * 0.06f));
        }

        // ------------------------------------------------------------------ input

        private Area HitTest(Point p)
        {
            float x = p.X / _scale, y = p.Y / _scale;
            if (InRect(x, y, W - 46f, 0f, 46f, 32f)) return Area.Close;
            if (y <= 40f) return Area.Titlebar;
            if (_working || _page == Page.Working) return Area.None;
            bool primaryEnabled = _page != Page.License || _accepted;
            if (primaryEnabled && InRect(x, y, 488f, 390f, 112f, 34f)) return _page == Page.Error ? Area.Retry : Area.Primary;
            if (_page != Page.Done && InRect(x, y, 386f, 390f, 92f, 34f)) return Area.Secondary;
            if (_page == Page.Welcome && _uninstall && InRect(x, y, 36f, 250f, 548f, 32f)) return Area.CheckRemoveData;
            if (_page == Page.License && InRect(x, y, 36f, 308f, 548f, 32f)) return Area.CheckAccept;
            if (_page == Page.Options)
            {
                if (InRect(x, y, 480f, 158f, 100f, 34f)) return Area.Browse;
                if (InRect(x, y, 36f, 220f, 548f, 34f)) return Area.CheckDesktop;
                if (InRect(x, y, 36f, 254f, 548f, 34f)) return Area.CheckStartMenu;
            }
            if (_page == Page.Done && !_uninstall && InRect(x, y, 36f, 270f, 260f, 32f)) return Area.CheckLaunch;
            return Area.None;
        }

        private static bool InRect(float x, float y, float rx, float ry, float rw, float rh)
        {
            return x >= rx && x <= rx + rw && y >= ry && y <= ry + rh;
        }

        private void HandleClick(Area area)
        {
            switch (area)
            {
                case Area.Close: RequestClose(); break;
                case Area.Secondary:
                    if (_page == Page.License) { _hover = Area.None; _pressed = Area.None; _page = Page.Welcome; Invalidate(); }
                    else if (_page == Page.Options) { _hover = Area.None; _pressed = Area.None; _page = Page.License; Invalidate(); }
                    else RequestClose();
                    SyncPathBox();
                    break;
                case Area.Primary:
                    if (_page == Page.Welcome) { _hover = Area.None; _pressed = Area.None; _page = Page.License; Invalidate(); }
                    else if (_page == Page.License && _accepted) { _hover = Area.None; _pressed = Area.None; _page = Page.Options; Invalidate(); }
                    else if (_page == Page.Options) StartWork();
                    else if (_page == Page.Done) Finish();
                    else if (_page == Page.Error) StartWork();
                    SyncPathBox();
                    break;
                case Area.Retry:
                    StartWork();
                    break;
                case Area.CheckLaunch:
                    _launchAfter = !_launchAfter;
                    Invalidate();
                    break;
                case Area.CheckRemoveData:
                    _removeData = !_removeData;
                    Invalidate();
                    break;
                case Area.CheckAccept:
                    _accepted = !_accepted;
                    Invalidate();
                    break;
                case Area.CheckDesktop:
                    _createDesktop = !_createDesktop;
                    Invalidate();
                    break;
                case Area.CheckStartMenu:
                    _createStartMenu = !_createStartMenu;
                    Invalidate();
                    break;
                case Area.Browse:
                    BrowseForInstallDir();
                    break;
            }
        }

        private void BrowseForInstallDir()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择 " + AppInfo.ProductName + " 的安装文件夹";
                dialog.ShowNewFolderButton = true;
                try
                {
                    if (!string.IsNullOrEmpty(_installPath) && Directory.Exists(_installPath)) dialog.SelectedPath = _installPath;
                    else
                    {
                        string parent = Path.GetDirectoryName(_installPath);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) dialog.SelectedPath = parent;
                    }
                }
                catch { }
                if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dialog.SelectedPath))
                {
                    SetInstallPath(dialog.SelectedPath);
                    SyncPathBox();
                    Invalidate();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Area hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = (hit != Area.None && hit != Area.Titlebar) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != Area.None)
            {
                _hover = Area.None;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Area hit = HitTest(e.Location);
            if (hit == Area.Titlebar)
            {
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, (IntPtr)0x0002, IntPtr.Zero);
                return;
            }
            if (hit != Area.None)
            {
                _pressed = hit;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            Area pressed = _pressed;
            _pressed = Area.None;
            if (pressed != Area.None && pressed == HitTest(e.Location)) HandleClick(pressed);
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (_working || _page == Page.Working) return true;
            if (key == Keys.Escape) { RequestClose(); return true; }
            if (key == Keys.Enter)
            {
                if (_page == Page.Welcome) { _page = Page.License; Invalidate(); }
                else if (_page == Page.License && _accepted) { _page = Page.Options; Invalidate(); }
                else if (_page == Page.Options) StartWork();
                else if (_page == Page.Done) Finish();
                else if (_page == Page.Error) StartWork();
                SyncPathBox();
                return true;
            }
            if (key == Keys.Space)
            {
                if (_pathBox != null && _pathBox.Focused) return base.ProcessCmdKey(ref msg, keyData);
                if (_page == Page.Done && !_uninstall) { _launchAfter = !_launchAfter; Invalidate(); return true; }
                if (_page == Page.License) { _accepted = !_accepted; Invalidate(); return true; }
                if (_page == Page.Options) { _createDesktop = !_createDesktop; Invalidate(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
