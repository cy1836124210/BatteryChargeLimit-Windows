using System;
using System.Drawing;
using System.Text;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using BatteryChargeLimit.Core;
using BatteryChargeLimit.Ui;

namespace BatteryChargeLimit.Gui
{
    internal sealed partial class MainForm
    {
        private const float PageX = 252f;
        private const float PageW = 760f;
        private const float CardsTop = 126f;

        private float S(float v) { return v * _scale; }
        private RectangleF R(float x, float y, float w, float h) { return new RectangleF(x * _scale, y * _scale, w * _scale, h * _scale); }

        // ---- layout constants shared with HitTest --------------------------------
        private RectangleF SetupInstallRect { get { return R(370f, 374f, 300f, 38f); } }
        private RectangleF SetupRetryRect { get { return R(420f, 454f, 200f, 30f); } }
        private RectangleF NavBatteryRect { get { return R(16f, 80f, 192f, 40f); } }
        private RectangleF NavPerformanceRect { get { return R(16f, 124f, 192f, 40f); } }
        private RectangleF NavDiagnosticsRect { get { return R(16f, 168f, 192f, 40f); } }
        private RectangleF NavAboutRect { get { return R(16f, 212f, 192f, 40f); } }
        private RectangleF GetPerfRect(int index) { return R(280f, 196f + index * 46f, 704f, 46f); }
        private RectangleF GetPresetRect(int index) { return R(604f, 192f + index * 36f, 392f, 36f); }
        private RectangleF ApplyButtonRect { get { return R(896f, 426f, 96f, 32f); } }
        private RectangleF GuardToggleHitRect { get { return R(942f, 512f, 60f, 40f); } }
        private RectangleF DiagLogRect { get { return R(648f, 576f, 96f, 34f); } }
        private RectangleF DiagRetestRect { get { return R(754f, 576f, 96f, 34f); } }
        private RectangleF DiagReapplyRect { get { return R(860f, 576f, 132f, 34f); } }
        private RectangleF AboutLogRect { get { return R(408f, 320f, 120f, 32f); } }
        private RectangleF AboutInstallRect { get { return R(276f, 320f, 120f, 32f); } }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            DrawWindowBackground(g);
            if (_fonts == null) return;

            if (HasSidebar) DrawSidebar(g);
            DrawTitleBar(g);
            switch (_screen)
            {
                case ScreenMode.Dashboard: DrawBatteryPage(g); break;
                case ScreenMode.Performance: DrawPerformancePage(g); break;
                case ScreenMode.Diagnostics: DrawDiagnosticsPage(g); break;
                case ScreenMode.About: DrawAboutPage(g); break;
                case ScreenMode.Setup: DrawSetupPage(g); break;
                case ScreenMode.Connecting: DrawConnectingPage(g); break;
            }
            DrawFooter(g);
            DrawWindowBorder(g);
        }

        private bool HasSidebar
        {
            get { return _screen == ScreenMode.Dashboard || _screen == ScreenMode.Performance || _screen == ScreenMode.Diagnostics || _screen == ScreenMode.About; }
        }

        // ------------------------------------------------------------------ chrome

        private void DrawWindowBackground(Graphics g)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0, 0, ClientSize.Width, ClientSize.Height),
                Color.FromArgb(246, 246, 246), Color.FromArgb(240, 240, 240), 45f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
        }

        private void DrawWindowBorder(Graphics g)
        {
            RectangleF rect = new RectangleF(0.5f * _scale, 0.5f * _scale, ClientSize.Width - _scale, ClientSize.Height - _scale);
            FluentGfx.StrokeRounded(g, rect, 8f * _scale, Color.FromArgb(214, 214, 214), Math.Max(1f, _scale));
        }

        private void DrawTitleBar(Graphics g)
        {
            // App identity, Windows 11 caption style
            DrawLogo(g, R(16f, 9f, 22f, 22f));
            FluentGfx.TextLeft(g, AppInfo.ProductName, _fonts.Ui(12.2f, FontStyle.Bold), FluentColors.TextPrimary,
                S(46f), S(6f), S(360f), S(28f));

            // Caption buttons: 46 x 32, as in Windows 11
            bool closeHover = _hover == HitArea.Close;
            bool closePressed = closeHover && _pressed == HitArea.Close;
            RectangleF closeRect = R(FluentLayout.WindowWidth - 46f, 0f, 46f, 32f);
            if (closeHover)
            {
                FluentGfx.FillRounded(g, R(FluentLayout.WindowWidth - 46f + 2f, 2f, 42f, 28f), S(4f),
                    closePressed ? Color.FromArgb(173, 38, 25) : FluentColors.CloseHover);
            }
            FluentIcons.Close(g, S(FluentLayout.WindowWidth - 23f), S(16f), S(12f), closeHover ? Color.White : FluentColors.TextPrimary, S(1.1f));

            bool minHover = _hover == HitArea.Minimize;
            bool minPressed = minHover && _pressed == HitArea.Minimize;
            if (minHover)
            {
                FluentGfx.FillRounded(g, R(FluentLayout.WindowWidth - 92f + 2f, 2f, 42f, 28f), S(4f),
                    minPressed ? Color.FromArgb(224, 224, 224) : Color.FromArgb(232, 232, 232));
            }
            FluentIcons.Minimize(g, S(FluentLayout.WindowWidth - 69f), S(16f), S(12f), FluentColors.TextPrimary, S(1.1f));
        }

        private void DrawSidebar(Graphics g)
        {
            // Sidebar surface
            FluentGfx.FillRounded(g, R(0f, 40f, FluentLayout.SidebarWidth, FluentLayout.WindowHeight - 40f), S(1f), FluentColors.SidebarBackground);
            using (Pen divider = new Pen(FluentColors.Divider, Math.Max(1f, _scale)))
            {
                g.DrawLine(divider, S(FluentLayout.SidebarWidth), S(40f), S(FluentLayout.SidebarWidth), S(FluentLayout.WindowHeight));
            }

            FluentGfx.TextLeft(g, "电源与电池", _fonts.Ui(11f, FontStyle.Bold), FluentColors.TextTertiary, S(28f), S(54f), S(180f), S(20f));

            bool connected = _state != null;
            DrawNavItem(g, NavBatteryRect, "电池", HitArea.NavBattery, _screen == ScreenMode.Dashboard, connected && !_busy, "battery");
            DrawNavItem(g, NavPerformanceRect, "性能", HitArea.NavPerformance, _screen == ScreenMode.Performance, connected && !_busy, "gauge");
            DrawNavItem(g, NavDiagnosticsRect, "诊断", HitArea.NavDiagnostics, _screen == ScreenMode.Diagnostics, connected && !_busy, "pulse");
            DrawNavItem(g, NavAboutRect, "关于", HitArea.NavAbout, _screen == ScreenMode.About, connected && !_busy, "info");

            if (_state != null) DrawSidebarServiceCard(g);
        }

        private void DrawNavItem(Graphics g, RectangleF rect, string text, HitArea area, bool selected, bool enabled, string icon)
        {
            bool hovered = enabled && _hover == area;
            bool pressed = hovered && _pressed == area;
            if (selected)
            {
                FluentGfx.FillRounded(g, rect, S(4f), FluentColors.SelectedNav);
                FluentGfx.FillRounded(g, new RectangleF(rect.X + S(1f), rect.Y + S(8f), S(3f), rect.Height - S(16f)), S(1.5f), FluentColors.Accent);
            }
            else if (hovered)
            {
                FluentGfx.FillRounded(g, rect, S(4f), pressed ? FluentColors.Pressed : FluentColors.Hover);
            }

            Color iconColor = selected ? FluentColors.Accent : FluentColors.TextSecondary;
            Color textColor = selected ? FluentColors.TextPrimary : (enabled ? FluentColors.TextPrimary : FluentColors.TextDisabled);
            if (!selected && enabled) textColor = FluentColors.TextSecondary;
            float cx = rect.X + S(21f);
            float cy = rect.Y + rect.Height / 2f;
            if (icon == "battery") FluentIcons.Battery(g, cx, cy, S(19f), iconColor, S(1.55f));
            else if (icon == "gauge") FluentIcons.Gauge(g, cx, cy, S(19f), iconColor, S(1.55f));
            else if (icon == "pulse") FluentIcons.Pulse(g, cx, cy, S(19f), iconColor, S(1.55f));
            else FluentIcons.Info(g, cx, cy, S(19f), iconColor, S(1.55f));

            FluentGfx.TextLeft(g, text, _fonts.Ui(13.2f, selected ? FontStyle.Bold : FontStyle.Regular), textColor,
                rect.X + S(42f), rect.Y, rect.Width - S(48f), rect.Height);
        }

        private void DrawSidebarServiceCard(Graphics g)
        {
            RectangleF card = R(16f, 628f, 192f, 54f);
            FluentGfx.DrawCard(g, card, _scale, false);
            FluentIcons.ShieldCheck(g, card.X + S(22f), card.Y + card.Height / 2f, S(19f), FluentColors.Accent, S(1.55f));
            FluentGfx.TextLeft(g, "守护服务", _fonts.Ui(11.5f, FontStyle.Bold), FluentColors.TextPrimary,
                card.X + S(38f), card.Y + S(7f), card.Width - S(46f), S(20f));

            bool on = _state != null && _state.AutoApply;
            string status = "运行中 · 自动应用" + (on ? "已启用" : "已暂停");
            Color color = on ? FluentColors.Success : FluentColors.Warning;
            FluentGfx.TextLeft(g, status, _fonts.Ui(10.3f, FontStyle.Regular), color,
                card.X + S(38f), card.Y + S(26f), card.Width - S(44f), S(18f));
        }

        private void DrawFooter(Graphics g)
        {
            if (HasSidebar)
            {
                FluentGfx.TextLeft(g, "关闭窗口后，后台守护服务会继续运行。", _fonts.Ui(10.8f, FontStyle.Regular), FluentColors.TextTertiary,
                    S(PageX), S(648f), S(520f), S(18f));
                FluentGfx.TextRight(g, "版本 " + AppInfo.Version + " · Battery Charge Limit", _fonts.Ui(10.8f, FontStyle.Regular), FluentColors.TextTertiary,
                    S(704f), S(648f), S(308f), S(18f));
            }
            else
            {
                FluentGfx.TextLeft(g, "电池充电上限 · Windows 版", _fonts.Ui(10.8f, FontStyle.Regular), FluentColors.TextTertiary,
                    S(28f), S(650f), S(420f), S(18f));
                FluentGfx.TextRight(g, "版本 " + AppInfo.Version + (_screen == ScreenMode.Setup ? " · 安装守护服务需要管理员权限" : " · 正在连接后台服务"),
                    _fonts.Ui(10.8f, FontStyle.Regular), FluentColors.TextTertiary, S(620f), S(650f), S(392f), S(18f));
            }
        }

        private void DrawLogo(Graphics g, RectangleF rect)
        {
            if (_logo != null)
            {
                g.DrawImage(_logo, rect);
                return;
            }
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, Color.FromArgb(0, 120, 212), Color.FromArgb(0, 90, 158), 45f))
            {
                FluentGfx.FillRounded(g, rect, rect.Width * 0.26f, brush);
            }
            FluentIcons.Battery(g, rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, rect.Width * 0.62f, Color.White, Math.Max(1f, rect.Width * 0.06f));
        }

        // ------------------------------------------------------------------ battery page

        private void DrawPageHeader(Graphics g, string title, string subtitle)
        {
            FluentGfx.TextLeft(g, title, _fonts.Ui(25f, FontStyle.Bold), FluentColors.TextPrimary, S(PageX), S(46f), S(600f), S(38f));
            FluentGfx.TextLeft(g, subtitle, _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextSecondary, S(PageX), S(87f), S(720f), S(20f));
        }

        private void DrawBatteryPage(Graphics g)
        {
            if (_state == null) return;
            DrawPageHeader(g, "电池", "管理充电上限、查看电池健康与守护状态。");

            DrawBatteryStatusCard(g);
            DrawInfoBar(g);
            DrawLimitCard(g);
            DrawGuardCard(g);
        }

        private void DrawBatteryStatusCard(Graphics g)
        {
            RectangleF card = R(PageX, CardsTop, 320f, 336f);
            FluentGfx.DrawCard(g, card, _scale, true);
            float x = PageX + 20f;
            float right = PageX + 320f - 20f;

            FluentGfx.TextLeft(g, "电池状态", _fonts.Ui(14.3f, FontStyle.Bold), FluentColors.TextPrimary, S(x), S(144f), S(200f), S(24f));

            int batteryPct = _state.BatteryPercent;
            int actualLimit = _state.FirmwareOk ? _state.ActualPercent : -1;
            string pctText = batteryPct >= 0 ? batteryPct + "%" : "--";
            Font big = _fonts.Ui(34f, FontStyle.Bold);
            float bigWidth = FluentGfx.Measure(g, pctText, big);
            FluentGfx.TextLeft(g, pctText, big, FluentColors.TextPrimary, S(x), S(174f), S(bigWidth / _scale + 14f), S(62f));

            string caption, mainText, detail;
            Color mainColor;
            DescribePower(_state, out caption, out mainText, out detail, out mainColor);
            float statusX = 418f;
            FluentGfx.TextLeft(g, caption, _fonts.Ui(10.6f, FontStyle.Regular), FluentColors.TextTertiary, S(statusX), S(178f), S(138f), S(18f));
            FluentGfx.TextLeft(g, mainText, _fonts.Ui(14.2f, FontStyle.Bold), mainColor, S(statusX), S(196f), S(138f), S(24f));
            FluentGfx.TextLeft(g, detail, _fonts.Ui(10.6f, FontStyle.Regular), FluentColors.TextSecondary, S(statusX), S(222f), S(138f), S(18f));

            // Battery level bar with a threshold tick
            float barX = x;
            float barY = 264f;
            float barW = right - x;
            float barH = 6f;
            FluentGfx.FillRounded(g, R(barX, barY, barW, barH), S(3f), FluentColors.Divider);
            if (batteryPct > 0)
            {
                float fillW = Math.Max(barH, barW * Math.Min(100, batteryPct) / 100f);
                FluentGfx.FillRounded(g, R(barX, barY, fillW, barH), S(3f), FluentColors.Accent);
            }
            if (actualLimit > 0 && actualLimit < 100)
            {
                float tickX = barX + barW * actualLimit / 100f;
                using (Pen tick = new Pen(FluentColors.Warning, Math.Max(2f, 2f * _scale)))
                {
                    tick.StartCap = LineCap.Round; tick.EndCap = LineCap.Round;
                    g.DrawLine(tick, S(tickX), S(barY - 4f), S(tickX), S(barY + barH + 4f));
                }
            }
            string limitCaption = actualLimit == 100 ? "不限制充电" : (actualLimit > 0 ? "充电上限 " + actualLimit + "%" : "充电上限 读取失败");
            FluentGfx.TextLeft(g, limitCaption, _fonts.Ui(10.9f, FontStyle.Regular), FluentColors.TextSecondary, S(x), S(278f), S(200f), S(18f));
            FluentGfx.TextRight(g, "电量 " + (batteryPct >= 0 ? batteryPct + "%" : "未知"), _fonts.Ui(10.9f, FontStyle.Regular), FluentColors.TextSecondary,
                S(x + 150f), S(278f), S(barW - 150f), S(18f));

            using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale)))
            {
                g.DrawLine(sep, S(x), S(306f), S(right), S(306f));
            }

            string limitValue;
            Color limitColor;
            if (!_state.FirmwareOk) { limitValue = "读取失败"; limitColor = FluentColors.Error; }
            else if (_state.ActualPercent == 100) { limitValue = "不限制"; limitColor = FluentColors.TextPrimary; }
            else { limitValue = _state.ActualPercent + "%"; limitColor = FluentColors.AccentDark; }
            string healthValue = _state.BatteryHealthPercent > 0 ? _state.BatteryHealthPercent + "%" : "—";
            string batteryName = string.IsNullOrEmpty(_state.BatteryName) ? "—" : _state.BatteryName;

            DrawInfoRow(g, 320f, "固件上限", limitValue, limitColor, x, right);
            using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale))) g.DrawLine(sep, S(x), S(356f), S(right), S(356f));
            DrawInfoRow(g, 356f, "电池健康", healthValue, FluentColors.TextPrimary, x, right);
            using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale))) g.DrawLine(sep, S(x), S(392f), S(right), S(392f));
            DrawInfoRow(g, 392f, "电池型号", batteryName, FluentColors.TextPrimary, x, right);
        }

        private void DrawInfoRow(Graphics g, float y, string label, string value, Color valueColor, float x, float right)
        {
            FluentGfx.TextLeft(g, label, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextSecondary, S(x), S(y), S(140f), S(34f));
            FluentGfx.TextRight(g, value, _fonts.Ui(12.2f, FontStyle.Bold), valueColor, S(x + 150f), S(y), S(right - x - 150f), S(34f));
        }

        private void DescribePower(DeviceState s, out string caption, out string mainText, out string detail, out Color mainColor)
        {
            bool online = s.PowerOnline;
            bool charging = s.Charging;
            int actual = s.FirmwareOk ? s.ActualPercent : -1;
            int battery = s.BatteryPercent;
            bool reached = online && !charging && actual > 0 && actual < 100 && battery >= actual - 1;

            caption = online ? "已接通电源" : "未接通电源";
            if (online && charging)
            {
                mainText = "正在充电";
                mainColor = FluentColors.Success;
                detail = actual > 0 && actual < 100 ? "目标上限 " + actual + "%" : "允许充满至 100%";
            }
            else if (reached)
            {
                mainText = "已达上限";
                mainColor = FluentColors.Accent;
                detail = "充到 " + actual + "% 后停止充电";
            }
            else if (online)
            {
                mainText = "未充电";
                mainColor = FluentColors.TextPrimary;
                detail = actual == 100 ? "当前不限制充电" : (actual > 0 ? "充电上限 " + actual + "%" : "读取固件状态中");
            }
            else if (s.Discharging)
            {
                mainText = "使用电池";
                mainColor = FluentColors.TextPrimary;
                detail = "拔电使用不受上限影响";
            }
            else
            {
                mainText = "状态未知";
                mainColor = FluentColors.TextSecondary;
                detail = "等待电源状态更新";
            }
        }

        private void DrawInfoBar(Graphics g)
        {
            RectangleF bar = R(PageX, 478f, 320f, 150f);
            FluentGfx.DrawInfoBar(g, bar, _scale);
            FluentIcons.Info(g, S(PageX + 22f), S(478f + 30f), S(19f), FluentColors.Accent, S(1.55f));
            FluentGfx.TextLeft(g, "充电上限由固件执行", _fonts.Ui(13f, FontStyle.Bold), FluentColors.TextPrimary,
                S(PageX + 44f), S(478f + 18f), S(250f), S(26f));
            Color body = Color.FromArgb(64, 64, 64);
            float lineY = 478f + 52f;
            FluentGfx.TextLeft(g, "插电时充到上限即停，可减缓电池老化。", _fonts.Ui(11.2f, FontStyle.Regular), body,
                S(PageX + 20f), S(lineY), S(286f), S(19f));
            FluentGfx.TextLeft(g, "截止由 EC 固件执行，Windows 只负责显示电量。", _fonts.Ui(11.2f, FontStyle.Regular), body,
                S(PageX + 20f), S(lineY + 19f), S(286f), S(19f));
            FluentGfx.TextLeft(g, "守护服务每 2 秒校验一次，丢失后自动恢复。", _fonts.Ui(11.2f, FontStyle.Regular), body,
                S(PageX + 20f), S(lineY + 38f), S(286f), S(19f));
            FluentGfx.TextLeft(g, "关闭窗口不会停止守护。", _fonts.Ui(11.2f, FontStyle.Regular), body,
                S(PageX + 20f), S(lineY + 57f), S(286f), S(19f));
        }

        private void DrawLimitCard(Graphics g)
        {
            RectangleF card = R(588f, CardsTop, 424f, 360f);
            FluentGfx.DrawCard(g, card, _scale, true);

            FluentGfx.TextLeft(g, "充电上限", _fonts.Ui(14.3f, FontStyle.Bold), FluentColors.TextPrimary, S(608f), S(142f), S(280f), S(24f));
            FluentGfx.TextLeft(g, "插电时充到设定值后停止。真正的截止由 EC 固件执行。", _fonts.Ui(11.3f, FontStyle.Regular), FluentColors.TextSecondary,
                S(608f), S(167f), S(384f), S(18f));

            for (int i = 0; i < TilePercents.Length; i++)
            {
                DrawPresetRow(g, i, TilePercents[i], TileLabels[i]);
            }

            // Inline status + Apply button
            string statusText;
            string kind;
            GetInlineStatus(out statusText, out kind);
            float cx = S(612f);
            float cy = S(426f + 16f);
            if (kind == "busy") FluentIcons.Spinner(g, cx, cy, S(6.5f), _spinPhase, FluentColors.Accent, S(1.9f));
            else if (kind != "none") FluentIcons.StatusLine(g, cx, cy, S(15f), kind);
            Color statusColor = kind == "ok" ? FluentColors.Success : (kind == "warn" ? FluentColors.Warning : (kind == "fail" ? FluentColors.Error : FluentColors.TextSecondary));
            if (kind == "busy") statusColor = FluentColors.TextSecondary;
            if (kind != "none") FluentGfx.TextLeft(g, statusText, _fonts.Ui(11.3f, FontStyle.Regular), statusColor, S(626f), S(426f), S(256f), S(32f));

            bool applied = IsAppliedNow();
            bool busyApply = _busy && _busyAction == "apply";
            string buttonText = busyApply ? "正在应用…" : (applied ? "已生效" : "应用");
            bool buttonEnabled = !_busy && !applied && _state != null;
            FluentGfx.DrawButton(g, ApplyButtonRect, buttonText, _fonts.Ui(12.2f, FontStyle.Bold),
                buttonEnabled, true, _hover == HitArea.Apply, _pressed == HitArea.Apply, busyApply, _spinPhase, _scale);
        }

        private bool IsAppliedNow()
        {
            if (_state == null || _selectedPercent < 0) return false;
            if (!_state.FirmwareOk) return false;
            return _selectedPercent == _state.DesiredPercent && _state.ActualPercent == _selectedPercent &&
                   string.IsNullOrEmpty(_state.SettingsError);
        }

        private void GetInlineStatus(out string text, out string kind)
        {
            text = "";
            kind = "none";
            if (_state == null) return;

            if (_busy && _busyAction == "apply") { text = "正在写入固件并回读…"; kind = "busy"; return; }
            if (_busy && _busyAction == "auto") { text = "正在更新自动应用设置…"; kind = "busy"; return; }
            if (!string.IsNullOrEmpty(_actionError)) { text = "应用失败，请重试或运行诊断"; kind = "fail"; return; }
            if (!_state.FirmwareOk) { text = "固件读取失败，请运行诊断"; kind = "fail"; return; }
            if (_selectedPercent != _state.DesiredPercent)
            {
                kind = "info";
                text = _state.ActualPercent == _selectedPercent ? "所选上限已在固件中，点击“应用”保存" : "点击右侧“应用”写入所选上限";
                return;
            }
            if (_state.ActualPercent != _state.DesiredPercent)
            {
                kind = "warn";
                text = _state.AutoApply ? "等待守护服务恢复 " + Protocol.PercentLabel(_state.DesiredPercent) + "…" : "固件未生效，点击“应用”重新写入";
                return;
            }
            if (!string.IsNullOrEmpty(_state.SettingsError)) { text = "配置已回退，请查看诊断"; kind = "warn"; return; }
            kind = "ok";
            text = _state.ActualPercent == 100 ? "已生效 · 当前不限制充电" : "已生效 · 固件回读 " + _state.ActualPercent + "%";
        }

        private void DrawPresetRow(Graphics g, int index, int pct, string label)
        {
            RectangleF row = GetPresetRect(index);
            HitArea area = PresetHitFor(pct);
            bool selected = _selectedPercent == pct;
            bool hovered = !_busy && _hover == area;
            bool pressed = hovered && _pressed == area;
            float radius = S(4f);
            RectangleF fillRect = new RectangleF(row.X, row.Y + S(1f), row.Width, row.Height - S(2f));

            if (selected)
            {
                FluentGfx.FillRounded(g, fillRect, radius, FluentColors.AccentSoft);
            }
            else if (hovered)
            {
                FluentGfx.FillRounded(g, fillRect, radius, pressed ? FluentColors.Pressed : FluentColors.Hover);
            }

            float cy = row.Y + row.Height / 2f;
            FluentGfx.DrawRadio(g, row.X + S(18f), cy, S(20f), selected, hovered, _scale);
            FluentGfx.TextLeft(g, pct + "%", _fonts.Display(14f, FontStyle.Bold),
                selected ? FluentColors.TextPrimary : FluentColors.TextPrimary, row.X + S(42f), row.Y, S(56f), row.Height);
            FluentGfx.TextLeft(g, label, _fonts.Ui(12.1f, selected ? FontStyle.Bold : FontStyle.Regular),
                selected ? FluentColors.TextPrimary : FluentColors.TextSecondary, row.X + S(102f), row.Y, S(276f), row.Height);
        }

        private void DrawGuardCard(Graphics g)
        {
            RectangleF card = R(588f, 502f, 424f, 126f);
            FluentGfx.DrawCard(g, card, _scale, true);
            bool on = _state.AutoApply;

            FluentIcons.ShieldCheck(g, S(618f), S(533f), S(21f), FluentColors.Accent, S(1.55f));
            FluentGfx.TextLeft(g, "自动重新应用", _fonts.Ui(14.3f, FontStyle.Bold), FluentColors.TextPrimary, S(638f), S(518f), S(280f), S(24f));
            FluentGfx.TextLeft(g, "开机、唤醒或电源切换后自动恢复设定值", _fonts.Ui(11.2f, FontStyle.Regular), FluentColors.TextSecondary,
                S(638f), S(544f), S(332f), S(18f));

            Color statusColor = on ? FluentColors.Success : FluentColors.Warning;
            using (SolidBrush dot = new SolidBrush(statusColor))
            {
                g.FillEllipse(dot, S(642f), S(577f), S(7f), S(7f));
            }
            FluentGfx.TextLeft(g, "守护服务运行中 · 自动应用" + (on ? "已启用" : "已暂停"), _fonts.Ui(11f, FontStyle.Regular), statusColor,
                S(656f), S(571f), S(270f), S(18f));

            RectangleF track = R(952f, 522f, 40f, 20f);
            bool hovered = !_busy && _hover == HitArea.GuardToggle;
            FluentGfx.DrawToggle(g, track, on, hovered, _scale);
            if (hovered)
            {
                FluentGfx.StrokeRounded(g, RectangleF.Inflate(track, S(2f), S(2f)), S(12f), FluentColors.Alpha(FluentColors.Accent, 70), S(1.2f));
            }
        }

        // ------------------------------------------------------------------ performance page

        private void DrawPerformancePage(Graphics g)
        {
            if (_state == null) return;
            DrawPageHeader(g, "性能", "档位随供电与适配器变化；由 EC 固件控制，切换后立即回读。");

            int[] menu = GetPerfMenuModes();
            RectangleF card = R(PageX, CardsTop, PageW, 260f);
            FluentGfx.DrawCard(g, card, _scale, true);
            FluentGfx.TextLeft(g, "性能模式", _fonts.Ui(14.3f, FontStyle.Bold), FluentColors.TextPrimary, S(276f), S(140f), S(300f), S(24f));
            string labels = "";
            for (int i = 0; i < menu.Length; i++)
            {
                if (i > 0) labels += " / ";
                labels += PerfModes.Label(menu[i]);
            }
            string contextLine = "当前供电：" + GetPerfContextText() + " · 可选档位：" + labels;
            FluentGfx.TextLeft(g, contextLine, _fonts.Ui(11.3f, FontStyle.Regular), FluentColors.TextSecondary,
                S(276f), S(165f), S(704f), S(18f));

            int displayMode = _state.PerfOk ? _state.PerfMode : -1;
            if (_busy && _busyAction == "perf" && _perfTarget >= 0) displayMode = _perfTarget;
            for (int i = 0; i < menu.Length; i++)
            {
                DrawPerfRow(g, i, menu[i], displayMode);
            }

            string statusText;
            string kind;
            if (_busy && _busyAction == "perf" && _perfTarget >= 0)
            {
                kind = "busy";
                statusText = "正在切换到 " + PerfModes.Label(_perfTarget) + " 并回读…";
            }
            else if (!_state.PerfOk)
            {
                kind = "fail";
                statusText = "读取性能模式失败：" + _state.PerfError;
            }
            else if (!string.IsNullOrEmpty(_actionError))
            {
                kind = "fail";
                statusText = "切换失败，请重试或查看诊断";
            }
            else
            {
                kind = "ok";
                statusText = string.Format("当前固件：{0}（0x{1:X2}）", PerfModes.Label(_state.PerfMode), _state.PerfMode);
            }

            float iconX = S(286f);
            float iconY = S(356f);
            if (kind == "busy") FluentIcons.Spinner(g, iconX, iconY, S(6.5f), _spinPhase, FluentColors.Accent, S(1.9f));
            else FluentIcons.StatusLine(g, iconX, iconY, S(15f), kind);
            Color color = kind == "ok" ? FluentColors.Success : (kind == "fail" ? FluentColors.Error : FluentColors.TextSecondary);
            FluentGfx.TextLeft(g, statusText, _fonts.Ui(11.4f, FontStyle.Regular), color, S(302f), S(344f), S(620f), S(24f));
            if (!(_busy && _busyAction == "perf") && _state.PerfOk)
            {
                FluentGfx.TextRight(g, "点击档位立即应用", _fonts.Ui(10.6f, FontStyle.Regular), FluentColors.TextTertiary,
                    S(820f), S(344f), S(168f), S(24f));
            }

            RectangleF info = R(PageX, 392f, PageW, 232f);
            FluentGfx.DrawInfoBar(g, info, _scale);
            FluentIcons.Info(g, S(274f), S(416f), S(19f), FluentColors.Accent, S(1.55f));
            FluentGfx.TextLeft(g, "智能模式是怎么工作的？", _fonts.Ui(13f, FontStyle.Bold), FluentColors.TextPrimary,
                S(296f), S(402f), S(400f), S(26f));

            string[] bullets = new string[]
            {
                "档位随供电策略变化：电池供电提供 智能 / 快速 / 节能；100W PD 等非 140W 适配器提供 安静 / 智能 / 快速；140W 适配器提供 安静 / 智能 / 狂暴。",
                "“智能模式”（0x09）是固件预设档位：EC 把档位值交给 Intel DTT，由 DTT 根据供电、温度与负载动态调整 CPU / GPU 的持续功耗（PL1 等），在性能与噪音之间自动取值。",
                "它不是识别具体应用或预测你的意图。公开资料称 TM2409 在 AC 下各档 DTT 持续功耗约为 安静 33W / 智能 49–64W / 快速 75W / 狂暴 95W；电池下另有映射，实际值随 BIOS、供电与散热变化。",
                "本应用只切换 0x08 档位，不写 DTT 表、Windows 电源模式或任意 TDP 瓦数；模式可能随重启、Fn+K 或小米电脑管家改变，本应用不会在后台覆盖它。"
            };
            DrawBullets(g, bullets, _fonts.Ui(10.6f, FontStyle.Regular), Color.FromArgb(64, 64, 64), 274f, 434f, 720f, 17.5f);
        }

        private void DrawPerfRow(Graphics g, int index, int mode, int displayMode)
        {
            RectangleF row = GetPerfRect(index);
            HitArea area = PerfHitFor(mode);
            bool selected = displayMode == mode;
            bool available = _state != null && _state.PerfOk && !_busy;
            bool hovered = available && _hover == area;
            bool pressed = hovered && _pressed == area;
            RectangleF fillRect = new RectangleF(row.X, row.Y + S(1f), row.Width, row.Height - S(2f));
            if (selected)
            {
                FluentGfx.FillRounded(g, fillRect, S(4f), FluentColors.AccentSoft);
            }
            else if (hovered)
            {
                FluentGfx.FillRounded(g, fillRect, S(4f), pressed ? FluentColors.Pressed : FluentColors.Hover);
            }

            float cy = row.Y + row.Height / 2f;
            FluentGfx.DrawRadio(g, row.X + S(22f), cy, S(20f), selected, hovered, _scale);
            FluentGfx.TextLeft(g, PerfModes.Label(mode), _fonts.Ui(13f, selected ? FontStyle.Bold : FontStyle.Regular),
                FluentColors.TextPrimary, row.X + S(46f), row.Y, S(116f), row.Height);
            FluentGfx.TextLeft(g, PerfModes.Description(mode), _fonts.Ui(11.4f, FontStyle.Regular),
                selected ? FluentColors.TextPrimary : FluentColors.TextSecondary, row.X + S(170f), row.Y, S(480f), row.Height);

            if (selected && _busy && _busyAction == "perf" && _perfTarget == mode)
            {
                FluentIcons.Spinner(g, row.Right - S(24f), cy, S(6.5f), _spinPhase, FluentColors.Accent, S(1.9f));
            }
        }

        private void DrawBullets(Graphics g, string[] bullets, Font font, Color color, float x, float y, float width, float lineHeight)
        {
            float lineY = y;
            foreach (string bullet in bullets)
            {
                string prefix = "· ";
                StringBuilder line = new StringBuilder(prefix);
                bool firstLine = true;
                for (int i = 0; i < bullet.Length; i++)
                {
                    char ch = bullet[i];
                    string candidate = line.ToString() + ch;
                    float available = S(width - (firstLine ? 0f : 12f));
                    if (FluentGfx.Measure(g, candidate, font) > available && line.Length > prefix.Length)
                    {
                        string shown = line.ToString();
                        FluentGfx.TextLeft(g, shown, font, color, S(x + (firstLine ? 0f : 12f)), S(lineY), S(width - (firstLine ? 0f : 12f)), S(lineHeight));
                        lineY += lineHeight;
                        line.Length = 0;
                        line.Append("  ");
                        line.Append(ch);
                        firstLine = false;
                    }
                    else
                    {
                        line.Append(ch);
                    }
                }
                if (line.ToString().Trim().Length > 0)
                {
                    FluentGfx.TextLeft(g, line.ToString(), font, color, S(x + (firstLine ? 0f : 12f)), S(lineY), S(width), S(lineHeight));
                    lineY += lineHeight;
                }
                lineY += 2f;
            }
        }

        // ------------------------------------------------------------------ diagnostics page

        private void DrawDiagnosticsPage(Graphics g)
        {
            DrawPageHeader(g, "诊断与自检", "只读检查服务与固件；不会更改充电上限。");

            RectangleF card = R(PageX, 126f, PageW, 504f);
            FluentGfx.DrawCard(g, card, _scale, true);

            if (_diagChecks != null && _diagChecks.Length > 0)
            {
                int count = _diagChecks.Length;
                float top = 148f;
                float available = 380f;
                float rowHeight = Math.Min(42f, available / count);
                for (int i = 0; i < count; i++)
                {
                    CheckItem check = _diagChecks[i];
                    float y = top + i * rowHeight;
                    float cy = y + rowHeight / 2f;
                    FluentIcons.StatusLine(g, S(PageX + 24f), S(cy), S(17f), string.IsNullOrEmpty(check.Status) ? "ok" : check.Status);
                    Gfx_TextPair(g, check.Name, check.Detail, y + 3f, rowHeight);
                    if (i < count - 1)
                    {
                        using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale)))
                        {
                            g.DrawLine(sep, S(PageX + 20f), S(y + rowHeight - 1f), S(PageX + PageW - 20f), S(y + rowHeight - 1f));
                        }
                    }
                }
            }
            else if (_diagLoading)
            {
                FluentIcons.Spinner(g, S(632f), S(326f), S(14f), _spinPhase, FluentColors.Accent, S(2.2f));
                FluentGfx.TextCenter(g, "正在执行只读自检…", _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextSecondary,
                    S(432f), S(352f), S(400f), S(24f));
            }
            else
            {
                bool hasError = !string.IsNullOrEmpty(_diagError);
                FluentIcons.StatusLine(g, S(PageX + PageW / 2f), S(298f), S(24f), hasError ? "fail" : "info");
                FluentGfx.TextCenter(g, hasError ? _diagError : "暂无诊断结果，点击“重新检测”运行自检。",
                    _fonts.Ui(12f, FontStyle.Regular), FluentColors.TextSecondary, S(402f), S(324f), S(460f), S(48f));
            }

            string message = "";
            if (!_diagLoading)
            {
                if (!string.IsNullOrEmpty(_diagError) && _diagChecks != null && _diagChecks.Length > 0) message = _diagError;
                else if (!string.IsNullOrEmpty(_diagMessage)) message = _diagMessage;
            }
            if (!string.IsNullOrEmpty(message))
            {
                Color color = message.IndexOf("失败", StringComparison.Ordinal) >= 0 || message.IndexOf("中断", StringComparison.Ordinal) >= 0
                    ? FluentColors.Error : FluentColors.AccentDark;
                FluentGfx.TextLeft(g, message, _fonts.Ui(10.9f, FontStyle.Regular), color,
                    S(PageX + 20f), S(548f), S(360f), S(26f));
            }

            bool logHover = _hover == HitArea.DiagLog;
            FluentGfx.DrawButton(g, DiagLogRect, "打开日志", _fonts.Ui(11.8f, FontStyle.Bold), true, false, logHover, _pressed == HitArea.DiagLog, false, _spinPhase, _scale);

            bool retestBusy = _diagLoading;
            FluentGfx.DrawButton(g, DiagRetestRect, retestBusy ? "检测中…" : "重新检测", _fonts.Ui(11.8f, FontStyle.Bold),
                !retestBusy, false, _hover == HitArea.DiagRetest, _pressed == HitArea.DiagRetest, false, _spinPhase, _scale);

            bool reapplyBusy = _busy && _busyAction == "diag";
            bool reapplyEnabled = !_diagLoading && !_busy;
            FluentGfx.DrawButton(g, DiagReapplyRect, reapplyBusy ? "正在应用…" : "立即重新应用", _fonts.Ui(11.8f, FontStyle.Bold),
                reapplyEnabled || reapplyBusy, true, _hover == HitArea.DiagReapply, _pressed == HitArea.DiagReapply, reapplyBusy, _spinPhase, _scale);
        }

        private void Gfx_TextPair(Graphics g, string name, string detail, float y, float rowHeight)
        {
            Gfx_TextPairCore(g, name, detail, y, rowHeight);
        }

        private void Gfx_TextPairCore(Graphics g, string name, string detail, float y, float rowHeight)
        {
            if (rowHeight >= 37f)
            {
                FluentGfx.TextLeft(g, name, _fonts.Ui(12.2f, FontStyle.Bold), FluentColors.TextPrimary, S(PageX + 44f), S(y), S(690f), S(19f));
                FluentGfx.TextLeft(g, detail, _fonts.Ui(10.9f, FontStyle.Regular), FluentColors.TextSecondary, S(PageX + 44f), S(y + 18f), S(690f), S(18f));
            }
            else
            {
                FluentGfx.TextLeft(g, name, _fonts.Ui(11.8f, FontStyle.Bold), FluentColors.TextPrimary, S(PageX + 44f), S(y + 1f), S(160f), S(rowHeight - 2f));
                FluentGfx.TextLeft(g, detail, _fonts.Ui(10.6f, FontStyle.Regular), FluentColors.TextSecondary, S(PageX + 210f), S(y + 1f), S(530f), S(rowHeight - 2f));
            }
        }

        // ------------------------------------------------------------------ about page

        private void DrawAboutPage(Graphics g)
        {
            DrawPageHeader(g, "关于", "应用信息、设备与支持。");

            RectangleF card = R(PageX, 126f, PageW, 260f);
            FluentGfx.DrawCard(g, card, _scale, true);
            DrawLogo(g, R(276f, 150f, 64f, 64f));
            FluentGfx.TextLeft(g, AppInfo.ProductName, _fonts.Ui(21f, FontStyle.Bold), FluentColors.TextPrimary, S(360f), S(148f), S(420f), S(34f));
            FluentGfx.TextLeft(g, "Battery Charge Limit · 版本 " + AppInfo.Version, _fonts.Ui(11.6f, FontStyle.Regular), FluentColors.TextSecondary,
                S(360f), S(184f), S(420f), S(20f));

            FluentGfx.TextLeft(g, "面向小米 / 红米笔记本（Bitland MIFS 固件）的 Windows 充电上限与守护工具。",
                _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, S(276f), S(236f), S(704f), S(20f));
            FluentGfx.TextLeft(g, "无需驱动，直接调用厂商 ACPI-WMI 接口；设置写入 EC 固件并回读校验。",
                _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, S(276f), S(257f), S(704f), S(20f));
            FluentGfx.TextLeft(g, "每 2 秒校验一次，开机、唤醒或电源切换后自动恢复。关闭窗口不会停止守护。",
                _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, S(276f), S(278f), S(704f), S(20f));

            FluentGfx.DrawButton(g, AboutInstallRect, "打开安装目录", _fonts.Ui(11.8f, FontStyle.Bold), true, false, _hover == HitArea.AboutInstall, _pressed == HitArea.AboutInstall, false, _spinPhase, _scale);
            FluentGfx.DrawButton(g, AboutLogRect, "打开日志目录", _fonts.Ui(11.8f, FontStyle.Bold), true, false, _hover == HitArea.AboutLog, _pressed == HitArea.AboutLog, false, _spinPhase, _scale);

            RectangleF infoCard = R(PageX, 402f, PageW, 226f);
            FluentGfx.DrawCard(g, infoCard, _scale, true);
            FluentGfx.TextLeft(g, "设备与运行信息", _fonts.Ui(14.3f, FontStyle.Bold), FluentColors.TextPrimary, S(276f), S(420f), S(320f), S(24f));

            string model = _state != null ? _state.Model : "未知";
            if (_state != null && !string.IsNullOrEmpty(_state.BatteryName)) model += " · 电池 " + _state.BatteryName;
            string bios = _state != null ? _state.BiosVersion : "未知";
            string service = _state != null ? ("运行中 · " + _state.ServiceAccount) : "未连接";
            string version = "v" + AppInfo.Version + (_state != null ? " · 守护服务 " + _state.ServiceVersion : "");

            float rowY = 450f;
            DrawAboutRow(g, rowY, "机型", model, true);
            DrawAboutRow(g, rowY + 28f, "BIOS", bios, true);
            DrawAboutRow(g, rowY + 56f, "守护服务", service, true);
            DrawAboutRow(g, rowY + 84f, "数据目录", Paths.DataDir, true);
            DrawAboutRow(g, rowY + 112f, "版本", version, false);
        }

        private void DrawAboutRow(Graphics g, float y, string label, string value, bool separator)
        {
            FluentGfx.TextLeft(g, label, _fonts.Ui(11.6f, FontStyle.Regular), FluentColors.TextSecondary, S(276f), S(y), S(110f), S(28f));
            FluentGfx.TextLeft(g, value, _fonts.Ui(11.8f, FontStyle.Regular), FluentColors.TextPrimary, S(392f), S(y), S(594f), S(28f));
            if (separator)
            {
                using (Pen sep = new Pen(FluentColors.Divider, Math.Max(1f, _scale)))
                {
                    g.DrawLine(sep, S(276f), S(y + 28f), S(PageX + PageW - 20f), S(y + 28f));
                }
            }
        }

        // ------------------------------------------------------------------ setup / connecting

        private void DrawConnectingPage(Graphics g)
        {
            FluentIcons.Spinner(g, S(520f), S(330f), S(14f), _spinPhase, FluentColors.Accent, S(2.4f));
            FluentGfx.TextCenter(g, "正在连接后台守护服务…", _fonts.Ui(12.8f, FontStyle.Regular), FluentColors.TextSecondary,
                S(320f), S(356f), S(400f), S(26f));
        }

        private void DrawSetupPage(Graphics g)
        {
            RectangleF card = R(220f, 132f, 600f, 404f);
            FluentGfx.DrawCard(g, card, _scale, true);
            DrawLogo(g, R(492f, 156f, 56f, 56f));

            FluentGfx.TextCenter(g, "安装并启用电池充电上限", _fonts.Ui(22.5f, FontStyle.Bold), FluentColors.TextPrimary,
                S(260f), S(224f), S(520f), S(38f));
            FluentGfx.TextCenter(g, "电池充电上限由一个轻量系统服务控制，界面本身无需管理员权限。",
                _fonts.Ui(12.1f, FontStyle.Regular), FluentColors.TextSecondary, S(250f), S(272f), S(540f), S(20f));
            FluentGfx.TextCenter(g, "点击下方按钮安装并启动守护服务，即可设置充电上限并查看固件回读。",
                _fonts.Ui(12.1f, FontStyle.Regular), FluentColors.TextSecondary, S(250f), S(294f), S(540f), S(20f));

            string status = _installing ? "正在安装守护服务…" : "服务状态：" + _serviceStatus;
            Color statusColor = _installing ? FluentColors.Warning : (_serviceStatus == "运行中" ? FluentColors.Success : FluentColors.Warning);
            Font statusFont = _fonts.Ui(11f, FontStyle.Regular);
            float statusWidth = FluentGfx.Measure(g, status, statusFont) + S(40f);
            RectangleF pill = new RectangleF(S(520f) - statusWidth / 2f, S(330f), statusWidth, S(28f));
            FluentGfx.FillRounded(g, pill, S(14f), FluentColors.Alpha(statusColor, 16));
            FluentGfx.StrokeRounded(g, pill, S(14f), FluentColors.Alpha(statusColor, 64), Math.Max(1f, _scale));
            using (SolidBrush dot = new SolidBrush(statusColor))
            {
                g.FillEllipse(dot, pill.X + S(14f), pill.Y + pill.Height / 2f - S(3.5f), S(7f), S(7f));
            }
            FluentGfx.TextLeft(g, status, statusFont, FluentColors.TextPrimary, pill.X + S(27f), pill.Y, statusWidth, pill.Height);

            bool installing = _installing;
            string buttonText = installing ? "正在安装并启动守护服务…" : (_serviceInstalled ? "启动并修复守护服务" : "安装并启用守护服务");
            FluentGfx.DrawButton(g, SetupInstallRect, buttonText, _fonts.Ui(13f, FontStyle.Bold),
                installing, true, _hover == HitArea.Install && !installing, _pressed == HitArea.Install, installing, _spinPhase, _scale);

            if (!string.IsNullOrEmpty(_setupMessage))
            {
                FluentGfx.TextCenter(g, _setupMessage, _fonts.Ui(11.1f, FontStyle.Regular),
                    _setupError ? FluentColors.Error : FluentColors.TextSecondary, S(250f), S(420f), S(540f), S(22f));
            }

            if (!installing)
            {
                bool retryHover = _hover == HitArea.Retry;
                bool retryPressed = retryHover && _pressed == HitArea.Retry;
                RectangleF retryRect = SetupRetryRect;
                if (retryHover) FluentGfx.FillRounded(g, retryRect, S(4f), retryPressed ? FluentColors.Pressed : FluentColors.Hover);
                FluentGfx.TextCenter(g, "重新检测服务状态", _fonts.Ui(11.5f, FontStyle.Regular), FluentColors.AccentDark,
                    retryRect.X, retryRect.Y, retryRect.Width, retryRect.Height);
            }
        }
    }
}
