using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using AorusControl.Hardware;

namespace AorusControl
{
    internal sealed class UiCapabilities
    {
        internal bool ProfilesAvailable { get; private set; }
        internal string ProfilesReason { get; private set; }
        internal bool FansAvailable { get; private set; }
        internal string FansReason { get; private set; }
        internal bool PowerAvailable { get; private set; }
        internal string PowerReason { get; private set; }
        internal bool DynamicBoostAvailable { get; private set; }
        internal string DynamicBoostReason { get; private set; }
        internal bool PowerPlanAvailable { get; private set; }
        internal string PowerPlanReason { get; private set; }
        internal bool ChargeAvailable { get; private set; }
        internal string ChargeReason { get; private set; }
        internal bool KeyboardAvailable { get; private set; }
        internal string KeyboardReason { get; private set; }
        internal bool RearAvailable { get; private set; }
        internal string RearReason { get; private set; }
        internal bool IdleAvailable { get; private set; }
        internal string IdleReason { get; private set; }
        internal bool DynamicVisible { get; private set; }

        internal static UiCapabilities ForNormal(AppSettings settings, DiscoverySnapshot discovery)
        {
            settings = settings ?? AppSettings.CreateDefaults();
            discovery = discovery ?? new DiscoverySnapshot();
            var policy = DeviceDiscovery.EvaluatePolicy(discovery);
            var conflict = ConflictReason(discovery.Processes);
            return new UiCapabilities
            {
                ProfilesAvailable = false,
                ProfilesReason = "Профили недоступны: CPUOC не используется, выбран ThrottleStop.",
                FansAvailable = policy.FansWriteAvailable,
                FansReason = policy.FansWriteAvailable ? null : (conflict ?? "WMI вентиляторов недоступен."),
                PowerAvailable = false,
                PowerReason = "GCC overlay не используется; выбран план питания Windows.",
                DynamicBoostAvailable = policy.DynamicBoostWriteAvailable,
                DynamicBoostReason = policy.DynamicBoostWriteAvailable ? null : (conflict ?? "WMI Dynamic Boost недоступен."),
                PowerPlanAvailable = true,
                ChargeAvailable = policy.ChargeWriteAvailable,
                ChargeReason = policy.ChargeWriteAvailable ? null : (conflict ?? "WMI зарядки недоступен."),
                KeyboardAvailable = policy.KeyboardWriteAvailable,
                KeyboardReason = policy.KeyboardWriteAvailable ? null : (conflict ?? "Подходящая клавиатура не обнаружена однозначно."),
                RearAvailable = policy.RearWriteAvailable,
                RearReason = policy.RearWriteAvailable ? null : (conflict ?? "Подходящая задняя панель не обнаружена однозначно."),
                IdleAvailable = policy.KeyboardWriteAvailable,
                IdleReason = policy.KeyboardWriteAvailable ? null : (conflict ?? "Подходящая клавиатура не обнаружена однозначно."),
                DynamicVisible = settings.FanTable != null
            };
        }

        internal static UiCapabilities ForDryRun(AppSettings settings)
        {
            settings = settings ?? AppSettings.CreateDefaults();
            return new UiCapabilities
            {
                ProfilesAvailable = false,
                FansAvailable = true,
                PowerAvailable = true,
                DynamicBoostAvailable = true,
                PowerPlanAvailable = true,
                ChargeAvailable = true,
                KeyboardAvailable = true,
                RearAvailable = true,
                IdleAvailable = true,
                DynamicVisible = settings.FanTable != null
            };
        }

        private static string ConflictReason(ProcessProbeState processes)
        {
            if ((processes & ProcessProbeState.GccRunning) != 0 && (processes & ProcessProbeState.OpenRgbRunning) != 0)
            {
                return "Запущены GCC и OpenRGB. Закройте их и повторите проверку.";
            }

            if ((processes & ProcessProbeState.GccRunning) != 0)
            {
                return "Запущен GCC. Закройте его и повторите проверку.";
            }

            if ((processes & ProcessProbeState.OpenRgbRunning) != 0)
            {
                return "Запущен OpenRGB. Закройте его и повторите проверку.";
            }

            if ((processes & ProcessProbeState.Unknown) != 0)
            {
                return "Не удалось проверить конфликтующие процессы.";
            }

            return null;
        }
    }

    internal sealed partial class MainForm : Form
    {
        private readonly ControlCoordinator _coordinator;
        private readonly AppSettings _settings;
        private readonly bool _dryRun;
        private readonly Func<bool, Tuple<bool, string>> _setAutostart;
        private readonly Action _persistSettings;
        private UiCapabilities _capabilities;
        private bool _loading;
        private bool _allowExit;
        private int _showMessage;
        private string _noticeText;
        private bool _noticeError;
        private int _keyboardBrightness;
        private int _rearBrightness;
        private ToolTip _hints;
        private readonly Timer _idleTimer;
        private readonly Timer _telemetryTimer;
        private bool _telemetryBusy;

        internal MainForm(
            ControlCoordinator coordinator,
            AppSettings settings,
            UiCapabilities capabilities,
            bool dryRun,
            Func<bool, Tuple<bool, string>> setAutostart,
            Action persistSettings = null)
        {
            _coordinator = coordinator ?? throw new ArgumentNullException("coordinator");
            _settings = settings ?? throw new ArgumentNullException("settings");
            _capabilities = capabilities ?? throw new ArgumentNullException("capabilities");
            _dryRun = dryRun;
            _setAutostart = setAutostart ?? throw new ArgumentNullException("setAutostart");
            _persistSettings = persistSettings;
            InitializeComponent();
            Icon = AppIcon.Load(32);
            ApplyControlHints();

            _loading = true;
            dryRunBanner.Visible = dryRun;
            if (dryRun)
            {
                Text += " — DRY RUN";
            }

            MarkChoiceButtons(keyboardEnableButtons, settings.KeyboardEnabled);
            SetBrightnessDisplay(LightingZone.Keyboard, settings.KeyboardBrightness);
            MarkChoiceButtons(rearEnableButtons, settings.RearLightEnabled);
            SetBrightnessDisplay(LightingZone.Rear, settings.RearBrightness);
            MarkChoiceButtons(dynamicBoostButtons, settings.DynamicBoost);
            MarkChoiceButtons(keyboardIdleButtons, settings.KeyboardIdleOffEnabled);
            if (settings.PowerPlan.HasValue)
            {
                MarkChoiceButtons(powerPlanButtons, settings.PowerPlan.Value);
            }

            _loading = false;
            RebuildFanButtons();
            ApplyCapabilities(capabilities);
            RefreshStates();
            _idleTimer = new Timer { Interval = (int)KeyboardIdleMonitor.PollInterval.TotalMilliseconds };
            _idleTimer.Tick += IdleTimerTick;
            _idleTimer.Start();
            _telemetryTimer = new Timer { Interval = TelemetryDisplay.PollIntervalMs };
            _telemetryTimer.Tick += TelemetryTimerTick;
            if (_coordinator.ReadTelemetry != null)
            {
                _telemetryTimer.Start();
                TelemetryTimerTick(this, EventArgs.Empty);
            }
        }

        private void ApplyControlHints()
        {
            _hints = new ToolTip
            {
                AutoPopDelay = 12000,
                InitialDelay = 400,
                ReshowDelay = 200,
                ShowAlways = true
            };
            HintButtons(powerPlanButtons, tag => PowerPlanHint((PowerPlanMode)tag));
            HintButtons(chargeButtons, tag => ChargeLimitHint((ChargeLimit)tag));
            HintButtons(dynamicBoostButtons, tag => (bool)tag
                ? "Включить: видеокарта может брать больше мощности, если не жарко."
                : "Выключить Dynamic Boost.");
            HintButtons(keyboardEnableButtons, tag => (bool)tag ? "Включить белую подсветку клавиатуры." : "Выключить подсветку клавиатуры.");
            HintButtons(keyboardIdleButtons, tag => (bool)tag
                ? "Через минуту без нажатий клавиш подсветка гаснет."
                : "Не гасить клавиатуру по бездействию.");
            HintButtons(rearEnableButtons, tag => (bool)tag ? "Включить белую полосу сзади." : "Выключить заднюю подсветку.");
            _hints.SetToolTip(keyboardBrightnessDown, "Сделать клавиатуру темнее на 10%.");
            _hints.SetToolTip(keyboardBrightnessUp, "Сделать клавиатуру ярче на 10%.");
            _hints.SetToolTip(rearBrightnessDown, "Сделать заднюю подсветку темнее на 10%.");
            _hints.SetToolTip(rearBrightnessUp, "Сделать заднюю подсветку ярче на 10%.");
            _hints.SetToolTip(retryButton, "Снова проверить оборудование.");
            _hints.SetToolTip(settingsButton, "Настройки.");
        }

        private void HintButtons(Control parent, Func<object, string> describe)
        {
            if (parent == null)
            {
                return;
            }

            foreach (Control control in parent.Controls)
            {
                if (control.Tag != null)
                {
                    _hints.SetToolTip(control, describe(control.Tag));
                }
            }
        }

        internal event EventHandler RetryRequested;

        internal int ShowMessage
        {
            get { return _showMessage; }
            set { _showMessage = value; }
        }

        internal void ApplyCapabilities(UiCapabilities capabilities)
        {
            _capabilities = capabilities ?? throw new ArgumentNullException("capabilities");
            SetEnabled(fanButtons, capabilities.FansAvailable, capabilities.FansReason);
            SetEnabled(powerPlanButtons, capabilities.PowerPlanAvailable, capabilities.PowerPlanReason);

            SetEnabled(dynamicBoostButtons, capabilities.DynamicBoostAvailable, capabilities.DynamicBoostReason);
            SetEnabled(chargeButtons, capabilities.ChargeAvailable, capabilities.ChargeReason);
            SetEnabled(keyboardEnableButtons, capabilities.KeyboardAvailable, capabilities.KeyboardReason);
            SetEnabled(keyboardIdleButtons, capabilities.IdleAvailable, capabilities.IdleReason);
            SetEnabled(rearEnableButtons, capabilities.RearAvailable, capabilities.RearReason);
            RefreshBrightnessButtons();
            ShowUnavailable(fanStatus, capabilities.FansAvailable, capabilities.FansReason);
            ShowUnavailable(powerStatus, capabilities.PowerPlanAvailable || capabilities.PowerAvailable || capabilities.ChargeAvailable || capabilities.DynamicBoostAvailable,
                capabilities.PowerPlanReason ?? capabilities.PowerReason ?? capabilities.ChargeReason ?? capabilities.DynamicBoostReason);
            ShowUnavailable(keyboardStatus, capabilities.KeyboardAvailable, capabilities.KeyboardReason);
            ShowUnavailable(rearStatus, capabilities.RearAvailable, capabilities.RearReason);
            RefreshStates();
        }

        internal void SetOverallStatus(string text, bool error)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string, bool>(SetOverallStatus), text, error);
                return;
            }

            _noticeText = text;
            _noticeError = error;
            RenderOverallStatus();
        }

        internal void ShowFromTray()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(ShowFromTray));
                return;
            }

            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        internal void ExitFromTray()
        {
            _allowExit = true;
            Close();
        }

        internal bool RetryVisible { get { return retryButton != null && retryButton.Visible; } }
        internal Size RetrySize { get { return retryButton == null ? Size.Empty : retryButton.Size; } }
        internal bool SettingsVisible { get { return settingsButton != null && settingsButton.Visible; } }

        internal Control KeyboardOffButton()
        {
            return FlagButton(keyboardEnableButtons, false);
        }

        internal Control KeyboardBrightnessPercent()
        {
            return keyboardBrightnessValue;
        }

        internal void AssertFooterFits()
        {
            if (overallStatus.Visible) EnsureFits(overallStatus);
            if (retryButton != null && retryButton.Visible) EnsureFits(retryButton);
            if (settingsButton != null && settingsButton.Visible) EnsureFits(settingsButton);
            EnsureFits(keyboardEnableButtons);
            EnsureFits(keyboardBrightnessUp);
            EnsureFits(keyboardIdleButtons);
            EnsureFits(rearEnableButtons);
            EnsureFits(rearBrightnessUp);
            if (chargeButtons == null || !chargeButtons.Visible)
            {
                throw new InvalidOperationException("chargeButtons must be visible.");
            }

            EnsureFits(chargeButtons);
            EnsureContained(chargeButtons, powerCard);
        }

        internal void AssertHorizontalLayout()
        {
            var fans = CardAt(0, 1);
            var power = CardAt(1, 1);
            var keyboard = CardAt(0, 2);
            var rear = CardAt(1, 2);
            SameRowLeftOf(fans, power);
            SameRowLeftOf(keyboard, rear);
            EnsureFits(fans);
            EnsureFits(power);
            EnsureFits(keyboard);
            EnsureFits(rear);
            EnsureContained(chargeButtons, powerCard);
            AssertSharedBaseline(keyboardBrightnessDown, keyboardBrightnessValue, keyboardBrightnessUp);
            AssertSharedBaseline(rearBrightnessDown, rearBrightnessValue, rearBrightnessUp);
            AssertLightingCellsEqual(
                keyboardEnableButtons, keyboardBrightnessDown, keyboardBrightnessValue, keyboardBrightnessUp);
            AssertLightingCellsEqual(
                rearEnableButtons, rearBrightnessDown, rearBrightnessValue, rearBrightnessUp);
            AssertPercentCell(keyboardBrightnessValue, keyboardBrightnessDown);
            AssertPercentCell(rearBrightnessValue, rearBrightnessDown);
            AssertFanGrid();
            AssertApproxWidth(dynamicBoostButtons, chargeButtons, 20);
            AssertApproxWidth(keyboardIdleButtons, keyboardCard, 20);
            AssertChoiceTextMiddle();
            AssertOpticalTextCenter();
        }

        internal static Rectangle GetBoundsOnAncestor(Control control, Control ancestor)
        {
            if (control == null) throw new ArgumentNullException("control");
            if (ancestor == null) throw new ArgumentNullException("ancestor");
            var x = 0;
            var y = 0;
            var current = control;
            while (current != null && current != ancestor)
            {
                x += current.Left;
                y += current.Top;
                current = current.Parent;
            }

            if (current != ancestor)
            {
                throw new InvalidOperationException("Control is not a descendant of the ancestor.");
            }

            return new Rectangle(x, y, control.Width, control.Height);
        }

        internal Control CardAt(int column, int row)
        {
            var control = cardsLayout.GetControlFromPosition(column, row);
            if (control == null)
            {
                throw new InvalidOperationException("Missing card at column " + column + ", row " + row + ".");
            }

            return control;
        }

        private void SameRowLeftOf(Control left, Control right)
        {
            var leftBounds = GetBoundsOnAncestor(left, this);
            var rightBounds = GetBoundsOnAncestor(right, this);
            if (leftBounds.Left >= rightBounds.Left || Math.Abs(leftBounds.Top - rightBounds.Top) > 24)
            {
                throw new InvalidOperationException(
                    "Cards not side-by-side: " + leftBounds + " vs " + rightBounds + ".");
            }
        }

        private void EnsureFits(Control control)
        {
            var bounds = GetBoundsOnAncestor(control, this);
            if (bounds.Left < 8 || bounds.Top < 0 || bounds.Right > ClientSize.Width - 8 || bounds.Bottom > ClientSize.Height - 8)
            {
                throw new InvalidOperationException(
                    control.AccessibleName + " clipped: " + bounds + " vs client " + ClientSize + ".");
            }
        }

        private static void EnsureContained(Control control, Control ancestor)
        {
            var bounds = GetBoundsOnAncestor(control, ancestor);
            if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > ancestor.ClientSize.Width || bounds.Bottom > ancestor.ClientSize.Height)
            {
                throw new InvalidOperationException(
                    control.AccessibleName + " clipped by " + ancestor.AccessibleName + ": " + bounds + " vs client " + ancestor.ClientSize + ".");
            }
        }

        private static void AssertSharedBaseline(Control down, Control value, Control up)
        {
            if (down == null || value == null || up == null)
            {
                throw new InvalidOperationException("Brightness row controls are missing.");
            }

            if (Math.Abs(down.Top - value.Top) > 8 || Math.Abs(value.Top - up.Top) > 8)
            {
                throw new InvalidOperationException(
                    "Brightness controls must share one baseline: " + down.Top + "/" + value.Top + "/" + up.Top + ".");
            }
        }

        private static void AssertLightingCellsEqual(
            Control enableButtons, Control down, Control percent, Control up)
        {
            AssertSameWidth(
                FlagButton(enableButtons, false),
                FlagButton(enableButtons, true),
                down,
                percent,
                up);
        }

        private static void AssertPercentCell(Control percent, Control minus)
        {
            if (percent == null || minus == null)
            {
                throw new InvalidOperationException("Percent cell or minus control is missing.");
            }

            if (percent.BackColor != ThemeControl)
            {
                throw new InvalidOperationException(
                    "Percent label BackColor must be ThemeControl, actual " + percent.BackColor + ".");
            }

            if (percent.Dock != DockStyle.Fill)
            {
                throw new InvalidOperationException(
                    "Percent label Dock must be Fill, actual " + percent.Dock + ".");
            }

            var percentLabel = percent as Label;
            if (percentLabel == null && percent.Controls.Count > 0)
            {
                percentLabel = percent.Controls[0] as Label;
            }

            if (percentLabel == null || percentLabel.TextAlign != ContentAlignment.MiddleCenter)
            {
                throw new InvalidOperationException(
                    "Percent label TextAlign must be MiddleCenter, actual " +
                    (percentLabel == null ? "missing" : percentLabel.TextAlign.ToString()) + ".");
            }

            if (Math.Abs(percent.Width - minus.Width) > 12)
            {
                throw new InvalidOperationException(
                    "Percent label width must match minus: " + percent.Width + " vs " + minus.Width + ".");
            }
        }

        private void AssertFanGrid()
        {
            RebuildFanButtons();
            Button first = null;
            var count = 0;
            var stackedAtOrigin = true;
            foreach (Control control in fanButtons.Controls)
            {
                var button = control as Button;
                if (button == null)
                {
                    continue;
                }

                var pos = fanButtons.GetPositionFromControl(button);
                if (pos.Column != count % 4 || pos.Row != count / 4)
                {
                    throw new InvalidOperationException(
                        "Fan button " + count + " (" + button.Text + ") must be at (" +
                        (count % 4) + "," + (count / 4) + "), actual (" +
                        pos.Column + "," + pos.Row + ").");
                }

                if (pos.Column != 0 || pos.Row != 0)
                {
                    stackedAtOrigin = false;
                }

                count++;
                if (button.AutoSize)
                {
                    throw new InvalidOperationException(
                        "Fan button must not AutoSize: " + button.Text + " " + button.Size + ".");
                }

                if (button.Height < 40)
                {
                    throw new InvalidOperationException(
                        "Fan button must be >= 40px: " + button.Text + " " + button.Size + ".");
                }

                if (first == null)
                {
                    first = button;
                }
                else if (Math.Abs(button.Width - first.Width) > 12)
                {
                    throw new InvalidOperationException(
                        "Fan buttons must share one width: " + first.Text + " " + first.Width +
                        " vs " + button.Text + " " + button.Width + ".");
                }

                AssertMiddleText(button);
            }

            if (count < 5)
            {
                throw new InvalidOperationException(
                    "Fan grid must have at least 5 buttons, actual " + count + ".");
            }

            if (stackedAtOrigin)
            {
                throw new InvalidOperationException(
                    "Fan buttons must not all sit in cell (0,0).");
            }

            if (fanButtons.RowCount < 2 && fanButtons.Height < 80)
            {
                throw new InvalidOperationException(
                    "Fan grid must have 2+ rows: count " + count + ", height " + fanButtons.Height + ".");
            }
        }

        private static void AssertApproxWidth(Control left, Control right, int tolerance)
        {
            if (left == null || right == null)
            {
                throw new InvalidOperationException("Width comparison controls are missing.");
            }

            if (Math.Abs(left.Width - right.Width) > tolerance)
            {
                throw new InvalidOperationException(
                    left.AccessibleName + " width " + left.Width + " must match " +
                    right.AccessibleName + " " + right.Width + " ±" + tolerance + ".");
            }
        }

        private static void AssertSameWidth(params Control[] controls)
        {
            if (controls == null || controls.Length == 0)
            {
                throw new InvalidOperationException("Same-width controls are missing.");
            }

            var first = controls[0];
            if (first == null)
            {
                throw new InvalidOperationException("Same-width first control is missing.");
            }

            for (var index = 1; index < controls.Length; index++)
            {
                var control = controls[index];
                if (control == null)
                {
                    throw new InvalidOperationException("Same-width control " + index + " is missing.");
                }

                if (Math.Abs(control.Width - first.Width) > 12)
                {
                    throw new InvalidOperationException(
                        "Lighting cells must share one width: " + first.AccessibleName + " " + first.Width +
                        " vs " + control.AccessibleName + " " + control.Width + ".");
                }
            }
        }

        private static Control FlagButton(Control parent, bool on)
        {
            if (parent == null)
            {
                throw new InvalidOperationException("Choice parent is missing.");
            }

            foreach (Control control in parent.Controls)
            {
                if (control.Tag is bool && (bool)control.Tag == on)
                {
                    return control;
                }
            }

            throw new InvalidOperationException(
                "Missing " + (on ? "Вкл" : "Выкл") + " in " + parent.AccessibleName + ".");
        }

        private void AssertChoiceTextMiddle()
        {
            AssertMiddleText(keyboardBrightnessValue);
            AssertMiddleText(rearBrightnessValue);
            AssertMiddleText(keyboardBrightnessDown);
            AssertMiddleText(keyboardBrightnessUp);
            AssertMiddleText(rearBrightnessDown);
            AssertMiddleText(rearBrightnessUp);
            AssertChoiceButtonsMiddle(fanButtons);
            AssertChoiceButtonsMiddle(keyboardEnableButtons);
            AssertChoiceButtonsMiddle(rearEnableButtons);
            AssertChoiceButtonsMiddle(keyboardIdleButtons);
            AssertChoiceButtonsMiddle(dynamicBoostButtons);
            AssertChoiceButtonsMiddle(powerPlanButtons);
            AssertChoiceButtonsMiddle(chargeButtons);
        }

        private static void AssertChoiceButtonsMiddle(Control parent)
        {
            if (parent == null)
            {
                return;
            }

            foreach (Control control in parent.Controls)
            {
                if (control is Button)
                {
                    AssertMiddleText(control);
                }
            }
        }

        private void AssertOpticalTextCenter()
        {
            AssertGlyphCentered(FlagButton(keyboardEnableButtons, false));
            AssertGlyphCentered(keyboardBrightnessDown);
            AssertGlyphCentered(keyboardBrightnessUp);
            Button fanChip = null;
            foreach (Control control in fanButtons.Controls)
            {
                fanChip = control as Button;
                if (fanChip != null)
                {
                    break;
                }
            }

            AssertGlyphCentered(fanChip);
            AssertGlyphCentered(retryButton);
            AssertGlyphCentered(keyboardBrightnessValue);
            AssertGlyphCentered(overallStatus);

            var retryBounds = GetBoundsOnAncestor(retryButton, this);
            var statusBounds = GetBoundsOnAncestor(overallStatus, this);
            var retryCenterY = retryBounds.Top + retryBounds.Height / 2;
            var statusCenterY = statusBounds.Top + statusBounds.Height / 2;
            if (Math.Abs(retryCenterY - statusCenterY) > 4)
            {
                throw new InvalidOperationException(
                    "Footer retry and status must share a vertical center ±4px: " +
                    retryCenterY + " vs " + statusCenterY + ".");
            }
        }

        private static void AssertGlyphCentered(Control control)
        {
            if (control == null)
            {
                throw new InvalidOperationException("Control for optical text center is missing.");
            }

            var button = control as Button;
            var label = control as Label;
            var compatible = button != null
                ? button.UseCompatibleTextRendering
                : label != null && label.UseCompatibleTextRendering;
            if (compatible)
            {
                throw new InvalidOperationException(
                    control.AccessibleName + " UseCompatibleTextRendering must be false.");
            }

            if (button != null && !(button is ChoiceButton))
            {
                throw new InvalidOperationException(control.AccessibleName + " must be ChoiceButton.");
            }

            if (label != null &&
                label.TextAlign == ContentAlignment.MiddleCenter &&
                !(label is CenteredLabel))
            {
                throw new InvalidOperationException(control.AccessibleName + " must be CenteredLabel.");
            }
        }

        private static void AssertMiddleText(Control control)
        {
            if (control == null)
            {
                throw new InvalidOperationException("Control for Middle TextAlign is missing.");
            }

            ContentAlignment align;
            var button = control as Button;
            var label = control as Label;
            if (button != null)
            {
                align = button.TextAlign;
            }
            else if (label != null)
            {
                align = label.TextAlign;
            }
            else
            {
                return;
            }

            if (align != ContentAlignment.MiddleLeft
                && align != ContentAlignment.MiddleCenter
                && align != ContentAlignment.MiddleRight)
            {
                throw new InvalidOperationException(
                    control.AccessibleName + " TextAlign must be Middle*, actual " + align + ".");
            }
        }

        internal static bool ShouldHideOnClose(bool allowExit, CloseReason reason)
        {
            return !allowExit && reason == CloseReason.UserClosing;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            TryEnableDarkTitleBar();
            KeyboardIdleMonitor.NoteActivity();
            KeyboardIdleMonitor.Register(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            TryEnableDarkTitleBar();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            KeyboardIdleMonitor.Unregister();
            base.OnHandleDestroyed(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _idleTimer.Stop();
            _idleTimer.Tick -= IdleTimerTick;
            _idleTimer.Dispose();
            _telemetryTimer.Stop();
            _telemetryTimer.Tick -= TelemetryTimerTick;
            _telemetryTimer.Dispose();
            if (settingsMenu != null)
            {
                settingsMenu.Dispose();
            }
            base.OnFormClosed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (ShouldHideOnClose(_allowExit, e.CloseReason))
            {
                e.Cancel = true;
                Hide();
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == KeyboardIdleMonitor.WmInput)
            {
                KeyboardIdleMonitor.NoteActivity();
                if (_coordinator.KeyboardIdleDimmed)
                {
                    BeginInvoke(new Action(() =>
                    {
                        var ignored = ApplyIdleAction(KeyboardIdleAction.Restore);
                    }));
                }
            }

            if (_showMessage != 0 && message.Msg == _showMessage)
            {
                ShowFromTray();
                return;
            }

            base.WndProc(ref message);
        }

        private async void FanButtonClick(object sender, EventArgs e)
        {
            var tag = ((Button)sender).Tag;
            if (tag is FanMode)
            {
                await RunOperation(() => _coordinator.SetFanMode((FanMode)tag)).ConfigureAwait(true);
                return;
            }

            var id = tag as string;
            if (id == "+")
            {
                await EditFanProfile(_coordinator.CreateFanProfileDraft(), false).ConfigureAwait(true);
                return;
            }

            var selected = DisplayedFanSelection(_coordinator.Fan, _settings) as string;
            if (string.Equals(selected, id, StringComparison.Ordinal))
            {
                var profile = FanProfiles.Find(_settings, id);
                if (profile != null)
                {
                    await EditFanProfile(profile, _settings.FanProfiles.Count > 1).ConfigureAwait(true);
                }

                return;
            }

            await RunOperation(() => _coordinator.SelectFanProfile(id)).ConfigureAwait(true);
            RebuildFanButtons();
        }

        private async Task EditFanProfile(FanProfile profile, bool canDelete)
        {
            using (var editor = new FanCurveEditorForm(profile, canDelete))
            {
                editor.ShowDialog(this);
                if (editor.Deleted)
                {
                    await RunOperation(() => _coordinator.DeleteFanProfile(profile.Id)).ConfigureAwait(true);
                }
                else if (editor.DialogResult == DialogResult.OK && editor.Result != null)
                {
                    await RunOperation(() => _coordinator.SaveFanProfile(editor.Result)).ConfigureAwait(true);
                }
            }

            RebuildFanButtons();
        }

        internal string[] FanChoiceLabels()
        {
            var labels = new List<string>();
            foreach (Control control in fanButtons.Controls)
            {
                labels.Add(control.Text);
            }

            return labels.ToArray();
        }

        internal int FanChoiceCount()
        {
            return fanButtons.Controls.Count;
        }

        internal int FanButtonsHeight
        {
            get { return fanButtons.Height; }
        }

        internal int KeyboardEnableButtonsHeight
        {
            get { return keyboardEnableButtons.Height; }
        }

        internal int RearEnableButtonsHeight
        {
            get { return rearEnableButtons.Height; }
        }

        internal int FanChoiceWidth(int index)
        {
            return fanButtons.Controls[index].Width;
        }

        internal int FanChoiceHeight(int index)
        {
            return fanButtons.Controls[index].Height;
        }

        internal TableLayoutPanelCellPosition FanChoiceCell(int index)
        {
            return fanButtons.GetPositionFromControl(fanButtons.Controls[index]);
        }

        internal Rectangle FanChoiceBounds(int index)
        {
            return fanButtons.Controls[index].Bounds;
        }

        internal static object DisplayedFanSelection(BlockState<FanMode> fan, AppSettings settings)
        {
            var choice = DisplayedChoice(fan);
            if (choice is FanMode && (FanMode)choice == FanMode.DynamicCustom && settings != null &&
                !string.IsNullOrEmpty(settings.ActiveFanProfileId))
            {
                return settings.ActiveFanProfileId;
            }

            return choice;
        }

        private async void PowerPlanClick(object sender, EventArgs e)
        {
            if (_loading || !powerPlanButtons.Enabled)
            {
                return;
            }

            var mode = (PowerPlanMode)((Button)sender).Tag;
            MarkChoiceButtons(powerPlanButtons, mode);
            var confirmed = await RunOperation(() => _coordinator.SetPowerPlan(mode)).ConfigureAwait(true);
            if (!confirmed)
            {
                var current = _coordinator.PowerPlan.HasConfirmed
                    ? _coordinator.PowerPlan.Confirmed
                    : (_settings.PowerPlan.HasValue ? _settings.PowerPlan.Value : (PowerPlanMode?)null);
                if (current.HasValue)
                {
                    MarkChoiceButtons(powerPlanButtons, current.Value);
                }
            }
        }

        private async void ChargeButtonClick(object sender, EventArgs e)
        {
            await RunOperation(() => _coordinator.SetChargeLimit((ChargeLimit)((Button)sender).Tag)).ConfigureAwait(true);
        }

        private async void DynamicBoostClick(object sender, EventArgs e)
        {
            if (_loading || !dynamicBoostButtons.Enabled)
            {
                return;
            }

            var enabled = (bool)((Button)sender).Tag;
            MarkChoiceButtons(dynamicBoostButtons, enabled);
            var confirmed = await RunOperation(() => _coordinator.SetDynamicBoost(enabled)).ConfigureAwait(true);
            if (!confirmed)
            {
                MarkChoiceButtons(dynamicBoostButtons, _coordinator.DynamicBoost.HasConfirmed
                    ? _coordinator.DynamicBoost.Confirmed
                    : _settings.DynamicBoost);
            }
        }

        private async void KeyboardIdleOffClick(object sender, EventArgs e)
        {
            if (_loading || !keyboardIdleButtons.Enabled)
            {
                return;
            }

            var enabled = (bool)((Button)sender).Tag;
            MarkChoiceButtons(keyboardIdleButtons, enabled);
            var succeeded = await RunOperation(() => _coordinator.SetKeyboardIdleOff(enabled)).ConfigureAwait(true);
            if (!succeeded)
            {
                MarkChoiceButtons(keyboardIdleButtons, _settings.KeyboardIdleOffEnabled);
            }
        }

        private async void IdleTimerTick(object sender, EventArgs e)
        {
            if (_loading || _capabilities == null || !_capabilities.KeyboardAvailable)
            {
                return;
            }

            var action = KeyboardIdleMonitor.Decide(
                _settings.KeyboardIdleOffEnabled,
                _settings.KeyboardEnabled && _settings.KeyboardBrightness > 0,
                _coordinator.KeyboardIdleDimmed,
                KeyboardIdleMonitor.ReadIdleDuration());
            if (action == KeyboardIdleAction.None)
            {
                return;
            }

            await ApplyIdleAction(action).ConfigureAwait(true);
        }

        private async void TelemetryTimerTick(object sender, EventArgs e)
        {
            if (_telemetryBusy || _coordinator.ReadTelemetry == null || IsDisposed)
            {
                return;
            }

            _telemetryBusy = true;
            try
            {
                var reading = await Task.Run(() => _coordinator.ReadTelemetry()).ConfigureAwait(true);
                if (!IsDisposed)
                {
                    ApplyTelemetry(reading);
                }
            }
            catch
            {
                if (!IsDisposed)
                {
                    ApplyTelemetry(null);
                }
            }
            finally
            {
                _telemetryBusy = false;
            }
        }

        private void ApplyTelemetry(TelemetryReading reading)
        {
            reading = reading ?? new TelemetryReading();
            cpuTempValue.Text = TelemetryDisplay.FormatTemperature(reading.CpuTemperature);
            cpuLoadValue.Text = TelemetryDisplay.FormatLoad(reading.CpuLoad);
            gpuTempValue.Text = TelemetryDisplay.FormatTemperature(reading.GpuTemperature);
            gpuLoadValue.Text = TelemetryDisplay.FormatLoad(reading.GpuLoad);
            fanPercentValue.Text = TelemetryDisplay.FormatFanPercent(reading.CpuDutyPercent, reading.GpuDutyPercent);
            fanRpmValue.Text = TelemetryDisplay.FormatFanRpm(reading.CpuRpm, reading.GpuRpm);
            statusCard.AccessibleDescription =
                "CPU " + cpuTempValue.Text + ", " + cpuLoadValue.Text +
                "; GPU " + gpuTempValue.Text + ", " + gpuLoadValue.Text +
                "; вентиляторы " + fanPercentValue.Text + ", " + fanRpmValue.Text;
        }

        private async Task ApplyIdleAction(KeyboardIdleAction action)
        {
            var succeeded = await RunOperation(() => _coordinator.ApplyKeyboardIdleDim(action == KeyboardIdleAction.Dim)).ConfigureAwait(true);
            if (!succeeded)
            {
                SetOverallStatus("Автоотключение клавиатуры не применено.", true);
            }
        }

        private async void KeyboardEnabledClick(object sender, EventArgs e)
        {
            if (_loading || !keyboardEnableButtons.Enabled)
            {
                return;
            }

            MarkChoiceButtons(keyboardEnableButtons, (bool)ChoiceTag(sender));
            await ApplyLighting(LightingZone.Keyboard).ConfigureAwait(true);
        }

        private async void RearEnabledClick(object sender, EventArgs e)
        {
            if (_loading || !rearEnableButtons.Enabled)
            {
                return;
            }

            MarkChoiceButtons(rearEnableButtons, (bool)ChoiceTag(sender));
            await ApplyLighting(LightingZone.Rear).ConfigureAwait(true);
        }

        private async void KeyboardBrightnessDownClick(object sender, EventArgs e)
        {
            await StepBrightnessAndApply(LightingZone.Keyboard, -10).ConfigureAwait(true);
        }

        private async void KeyboardBrightnessUpClick(object sender, EventArgs e)
        {
            await StepBrightnessAndApply(LightingZone.Keyboard, 10).ConfigureAwait(true);
        }

        private async void RearBrightnessDownClick(object sender, EventArgs e)
        {
            await StepBrightnessAndApply(LightingZone.Rear, -10).ConfigureAwait(true);
        }

        private async void RearBrightnessUpClick(object sender, EventArgs e)
        {
            await StepBrightnessAndApply(LightingZone.Rear, 10).ConfigureAwait(true);
        }

        private async Task StepBrightnessAndApply(LightingZone zone, int delta)
        {
            if (_loading)
            {
                return;
            }

            var current = zone == LightingZone.Keyboard ? _keyboardBrightness : _rearBrightness;
            var next = StepBrightness(current, delta);
            if (next == current)
            {
                return;
            }

            SetBrightnessDisplay(zone, next);
            var enabled = zone == LightingZone.Keyboard ? SelectedFlag(keyboardEnableButtons) : SelectedFlag(rearEnableButtons);
            var available = zone == LightingZone.Keyboard ? _capabilities.KeyboardAvailable : _capabilities.RearAvailable;
            if (available && enabled)
            {
                await ApplyLighting(zone).ConfigureAwait(true);
            }
        }

        private async Task<bool> ApplyLighting(LightingZone zone)
        {
            var succeeded = await RunOperation(() => zone == LightingZone.Keyboard
                ? _coordinator.SetLighting(zone, SelectedFlag(keyboardEnableButtons), _keyboardBrightness)
                : _coordinator.SetLighting(zone, SelectedFlag(rearEnableButtons), _rearBrightness)).ConfigureAwait(true);
            var state = zone == LightingZone.Keyboard ? _coordinator.Keyboard : _coordinator.Rear;
            if (!succeeded && state.State == ApplyState.Unknown && !state.LastWriteOccurred)
            {
                var confirmed = state.HasConfirmed ? state.Confirmed : null;
                _loading = true;
                if (zone == LightingZone.Keyboard)
                {
                    MarkChoiceButtons(keyboardEnableButtons, confirmed == null ? _settings.KeyboardEnabled : confirmed.Enabled);
                    SetBrightnessDisplay(zone, confirmed == null ? _settings.KeyboardBrightness : confirmed.Brightness);
                }
                else
                {
                    MarkChoiceButtons(rearEnableButtons, confirmed == null ? _settings.RearLightEnabled : confirmed.Enabled);
                    SetBrightnessDisplay(zone, confirmed == null ? _settings.RearBrightness : confirmed.Brightness);
                }
                _loading = false;
            }
            return succeeded;
        }

        private async Task<bool> RunOperation(Func<Task<bool>> operation)
        {
            try
            {
                var pending = operation();
                RefreshStates();
                var result = await pending.ConfigureAwait(true);
                RefreshStates();
                return result;
            }
            catch (Exception exception)
            {
                SetOverallStatus("Ошибка: " + exception.GetBaseException().Message, true);
                RefreshStates();
                return false;
            }
        }

        private void RetryButtonClick(object sender, EventArgs e)
        {
            var handler = RetryRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void SettingsButtonClick(object sender, EventArgs e)
        {
            autostartMenuItem.Checked = _settings.StartWithWindows;
            autostartMenuItem.Enabled = !_dryRun;
            launchThrottleStopMenuItem.Checked = _settings.LaunchThrottleStopOnStart;
            launchThrottleStopMenuItem.Enabled = !_dryRun;
            pickThrottleStopMenuItem.Enabled = !_dryRun;
            settingsMenu.Show(settingsButton, new Point(0, settingsButton.Height));
        }

        private void SettingsAutostartClick(object sender, EventArgs e)
        {
            autostartMenuItem.Checked = ApplyStartWithWindows(!autostartMenuItem.Checked);
        }

        private void SettingsLaunchThrottleStopClick(object sender, EventArgs e)
        {
            if (_dryRun)
            {
                return;
            }

            var enable = !launchThrottleStopMenuItem.Checked;
            if (enable && !ThrottleStopLaunch.IsUsablePath(_settings.ThrottleStopPath) && !TryPickThrottleStopPath())
            {
                launchThrottleStopMenuItem.Checked = false;
                return;
            }

            _settings.LaunchThrottleStopOnStart = enable;
            PersistSettings();
            launchThrottleStopMenuItem.Checked = enable;
        }

        private void SettingsPickThrottleStopClick(object sender, EventArgs e)
        {
            if (_dryRun)
            {
                return;
            }

            if (TryPickThrottleStopPath())
            {
                PersistSettings();
            }
        }

        private bool TryPickThrottleStopPath()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "ThrottleStop";
                dialog.Filter = "ThrottleStop|ThrottleStop.exe";
                dialog.FileName = ThrottleStopLaunch.FileName;
                dialog.CheckFileExists = true;
                if (ThrottleStopLaunch.IsUsablePath(_settings.ThrottleStopPath))
                {
                    dialog.InitialDirectory = System.IO.Path.GetDirectoryName(_settings.ThrottleStopPath);
                }

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return false;
                }

                if (!ThrottleStopLaunch.IsUsablePath(dialog.FileName))
                {
                    SetOverallStatus("Нужен файл ThrottleStop.exe.", true);
                    return false;
                }

                _settings.ThrottleStopPath = dialog.FileName;
                return true;
            }
        }

        private void PersistSettings()
        {
            if (_persistSettings != null)
            {
                _persistSettings();
            }
        }

        internal bool StartWithWindowsEnabled
        {
            get { return _settings.StartWithWindows; }
        }

        internal void RequestDiscoveryRetry()
        {
            RetryButtonClick(this, EventArgs.Empty);
        }

        internal bool ApplyStartWithWindows(bool enabled)
        {
            if (_dryRun)
            {
                return _settings.StartWithWindows;
            }

            var result = _setAutostart(enabled);
            _settings.StartWithWindows = result.Item1;
            if (result.Item2 != null)
            {
                SetOverallStatus(result.Item2, true);
            }

            return result.Item1;
        }

        private void RefreshStates()
        {
            if (_capabilities.FansAvailable)
            {
                SetHint(fanStatus, FanStatusHint(_coordinator.Fan, _settings));
            }
            else
            {
                ShowUnavailable(fanStatus, false, _capabilities.FansReason);
            }

            if (_capabilities.ChargeAvailable)
            {
                SetHint(powerStatus, ChargeLimitHint(DisplayedCharge(_coordinator.Charge)));
            }
            else if (_capabilities.PowerPlanAvailable)
            {
                var plan = DisplayedPowerPlan(_coordinator.PowerPlan, _settings.PowerPlan.HasValue);
                SetHint(powerStatus, plan == null ? "Выберите план Windows." : PowerPlanHint((PowerPlanMode)plan));
            }
            else
            {
                ShowUnavailable(powerStatus, false,
                    _capabilities.PowerPlanReason ?? _capabilities.PowerReason ?? _capabilities.ChargeReason ?? _capabilities.DynamicBoostReason);
            }

            MarkChoiceButtons(fanButtons, DisplayedFanSelection(_coordinator.Fan, _settings));
            MarkChoiceButtons(chargeButtons, DisplayedChoice(_coordinator.Charge));
            MarkChoiceButtons(powerPlanButtons, DisplayedPowerPlan(_coordinator.PowerPlan, _settings.PowerPlan.HasValue));
            MarkChoiceButtons(dynamicBoostButtons, DisplayedChoice(_coordinator.DynamicBoost));
            MarkChoiceButtons(keyboardEnableButtons, _coordinator.Keyboard.HasApplying
                ? _coordinator.Keyboard.Applying.Enabled
                : (_coordinator.Keyboard.HasConfirmed ? _coordinator.Keyboard.Confirmed.Enabled : _settings.KeyboardEnabled));
            MarkChoiceButtons(rearEnableButtons, _coordinator.Rear.HasApplying
                ? _coordinator.Rear.Applying.Enabled
                : (_coordinator.Rear.HasConfirmed ? _coordinator.Rear.Confirmed.Enabled : _settings.RearLightEnabled));
            MarkChoiceButtons(keyboardIdleButtons, _settings.KeyboardIdleOffEnabled);

            Render(keyboardStatus, "Клавиатура", _coordinator.Keyboard,
                value => DescribeKeyboardStatus(value, _coordinator.KeyboardIdleDimmed),
                _capabilities.KeyboardAvailable, _capabilities.KeyboardReason);
            Render(rearStatus, "Задняя подсветка", _coordinator.Rear,
                value => value == null ? "состояние не задано" : (value.Enabled ? "включена, " + value.Brightness + " %" : "выключена"),
                _capabilities.RearAvailable, _capabilities.RearReason);
            RenderOverallStatus();
        }

        private static void SetHint(Label label, string text)
        {
            if (label == null)
            {
                return;
            }

            label.Text = text ?? string.Empty;
            label.ForeColor = ThemeMuted;
            label.AccessibleDescription = label.Text;
        }

        private static void Render<T>(Label label, string name, BlockState<T> state, Func<T, string> describe, bool available, string unavailableReason)
        {
            if (!available)
            {
                ShowUnavailable(label, false, unavailableReason);
                return;
            }

            var value = state.HasApplying ? state.Applying : (state.HasConfirmed ? state.Confirmed : state.Desired);
            RenderStatus(label, name + ": " + describe(value), state.State, state.LastError);
        }

        private static void RenderStatus(Label label, string prefix, ApplyState state, string error)
        {
            label.Text = FormatStatusLine(prefix, state, error);
            label.ForeColor = StatusColor(state);
            label.AccessibleDescription = label.Text;
        }

        internal static string FormatStatusLine(string prefix, ApplyState state, string error)
        {
            switch (state)
            {
                case ApplyState.Applying:
                    return prefix + "…";
                case ApplyState.Confirmed:
                    return prefix;
                case ApplyState.Partial:
                    return prefix + ": " + (error ?? "частично применено");
                default:
                    return string.IsNullOrWhiteSpace(error) ? prefix : prefix + ": " + error;
            }
        }

        internal static void StyleChoiceButton(Button button, bool selected)
        {
            StyleChoiceSurface(button, selected);
        }

        internal static void StyleChoiceSurface(Control control, bool selected)
        {
            if (control == null)
            {
                return;
            }

            var onValue = control.Tag is bool && (bool)control.Tag;
            var emphasize = selected && (!(control.Tag is bool) || onValue);
            control.BackColor = emphasize ? ThemeAccent : (selected ? ThemeSelectedOff : ThemeControl);
            control.ForeColor = emphasize ? Color.Black : ThemeText;
            foreach (Control child in control.Controls)
            {
                var childLabel = child as Label;
                if (childLabel != null)
                {
                    childLabel.ForeColor = control.ForeColor;
                }
            }

            var button = control as Button;
            if (button == null)
            {
                return;
            }

            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = emphasize
                ? Color.FromArgb(255, 132, 40)
                : Color.FromArgb(62, 62, 62);
            button.FlatAppearance.MouseDownBackColor = emphasize
                ? Color.FromArgb(230, 90, 0)
                : Color.FromArgb(40, 40, 40);
        }

        private static Color StatusColor(ApplyState state)
        {
            switch (state)
            {
                case ApplyState.Applying:
                    return Color.FromArgb(232, 176, 64);
                case ApplyState.Confirmed:
                    return ThemeMuted;
                case ApplyState.Partial:
                    return ThemeDanger;
                default:
                    return ThemeMuted;
            }
        }

        private void RebuildFanButtons()
        {
            var profileCount = _settings.FanProfiles == null ? 0 : _settings.FanProfiles.Count;
            var count = 4 + profileCount;
            if (_settings.FanProfiles == null || profileCount < FanProfiles.MaxCount)
            {
                count++;
            }

            var rows = Math.Max(2, (count + 3) / 4);
            fanButtons.SuspendLayout();
            fanButtons.Controls.Clear();
            fanButtons.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
            fanButtons.ColumnStyles.Clear();
            fanButtons.RowStyles.Clear();
            fanButtons.ColumnCount = 4;
            fanButtons.RowCount = rows;
            for (var column = 0; column < 4; column++)
            {
                fanButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            }

            for (var row = 0; row < rows; row++)
            {
                fanButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            }

            fanButtons.Height = rows * 56 + (rows - 1) * 4;

            AddFanChoiceButton(FanModeName(FanMode.Quiet), FanMode.Quiet, FanModeHint(FanMode.Quiet));
            AddFanChoiceButton(FanModeName(FanMode.Normal), FanMode.Normal, FanModeHint(FanMode.Normal));
            AddFanChoiceButton(FanModeName(FanMode.Gaming), FanMode.Gaming, FanModeHint(FanMode.Gaming));
            AddFanChoiceButton(FanModeName(FanMode.Turbo), FanMode.Turbo, FanModeHint(FanMode.Turbo));
            if (_settings.FanProfiles != null)
            {
                foreach (var profile in _settings.FanProfiles)
                {
                    AddFanChoiceButton(profile.Name, profile.Id, profile.Name);
                }
            }

            if (_settings.FanProfiles == null || _settings.FanProfiles.Count < FanProfiles.MaxCount)
            {
                AddFanChoiceButton("+", "+", "Новый профиль кривой");
            }

            fanButtons.ResumeLayout(true);
            fanButtons.PerformLayout();
            MarkChoiceButtons(fanButtons, DisplayedFanSelection(_coordinator.Fan, _settings));
        }

        private void AddFanChoiceButton(string text, object tag, string hint)
        {
            var index = fanButtons.Controls.Count;
            var column = index % 4;
            var row = index / 4;
            var button = ActionButton(text, text);
            button.AutoSize = false;
            button.AutoEllipsis = false;
            button.Dock = DockStyle.Fill;
            button.Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.Margin = new Padding(column == 0 ? 0 : 4, row == 0 ? 0 : 4, 0, 0);
            button.Tag = tag;
            button.Click += FanButtonClick;
            StyleChoiceButton(button, false);
            if (_hints != null)
            {
                _hints.SetToolTip(button, hint);
            }

            fanButtons.Controls.Add(button, column, row);
            fanButtons.SetCellPosition(button, new TableLayoutPanelCellPosition(column, row));
        }

        private static string FanStatusHint(BlockState<FanMode> fan, AppSettings settings)
        {
            var selection = DisplayedFanSelection(fan, settings) as string;
            if (selection != null)
            {
                var profile = FanProfiles.Find(settings, selection);
                return profile == null ? FanModeHint(FanMode.DynamicCustom) : "Своя кривая: " + profile.Name + ".";
            }

            var mode = DisplayedChoice(fan);
            return mode is FanMode ? FanModeHint((FanMode)mode) : string.Empty;
        }

        internal static string FanModeName(FanMode mode)
        {
            switch (mode)
            {
                case FanMode.Quiet:
                    return "Тихий";
                case FanMode.Normal:
                    return "Обычный";
                case FanMode.Gaming:
                    return "Игра";
                case FanMode.Turbo:
                    return "Турбо";
                case FanMode.DynamicCustom:
                    return "Пользовательский";
                default:
                    return mode.ToString();
            }
        }

        internal static string FanModeHint(FanMode mode)
        {
            switch (mode)
            {
                case FanMode.Quiet:
                    return "Тише и холоднее: вентиляторы почти не слышны.";
                case FanMode.Normal:
                    return "Обычный режим ноутбука.";
                case FanMode.Gaming:
                    return "Громче: лучше держит температуру в играх.";
                case FanMode.Turbo:
                    return "Максимальные обороты, самый шумный.";
                case FanMode.DynamicCustom:
                    return "Твоя кривая, импортированная из GCC.";
                default:
                    return FanModeName(mode);
            }
        }

        internal static string ChargeLimitName(ChargeLimit limit)
        {
            return ((int)limit) + "%";
        }

        internal static string ChargeLimitHint(ChargeLimit limit)
        {
            switch (limit)
            {
                case ChargeLimit.Full:
                    return "Заряжать до 100%. Полный запас, батарея изнашивается быстрее.";
                case ChargeLimit.Balanced:
                    return "Остановить заряд на 80%. Обычно лучший компромисс.";
                case ChargeLimit.Lifespan:
                    return "Остановить заряд на 60%. Максимальный ресурс батареи.";
                default:
                    return ChargeLimitName(limit);
            }
        }

        internal static string PowerPlanShortName(PowerPlanMode mode)
        {
            switch (mode)
            {
                case PowerPlanMode.PowerSaver:
                    return "Экономия";
                case PowerPlanMode.Balanced:
                    return "Баланс";
                case PowerPlanMode.HighPerformance:
                    return "Высокая";
                case PowerPlanMode.UltimatePerformance:
                    return "Максимум";
                default:
                    return mode.ToString();
            }
        }

        internal static string PowerPlanHint(PowerPlanMode mode)
        {
            switch (mode)
            {
                case PowerPlanMode.PowerSaver:
                    return "План Windows «Экономия энергии»: меньше мощность, тише и дольше от батареи.";
                case PowerPlanMode.Balanced:
                    return "План Windows «Сбалансированная»: обычная работа.";
                case PowerPlanMode.HighPerformance:
                    return "План Windows «Высокая производительность».";
                case PowerPlanMode.UltimatePerformance:
                    return "План Windows «Максимальная производительность»: минимум ограничений.";
                default:
                    return PowerPlanShortName(mode);
            }
        }

        internal static string DynamicBoostName(bool enabled)
        {
            return enabled ? "Вкл" : "Выкл";
        }

        internal static object DisplayedPowerPlan(BlockState<PowerPlanMode> state, bool saved)
        {
            if (state != null && (state.HasApplying || state.HasConfirmed || saved))
            {
                return DisplayedChoice(state);
            }

            return null;
        }

        private static ChargeLimit DisplayedCharge(BlockState<ChargeLimit> state)
        {
            return (ChargeLimit)DisplayedChoice(state);
        }

        private static void ShowUnavailable(Label label, bool available, string reason)
        {
            if (available)
            {
                return;
            }

            label.Text = "Недоступно: " + (reason ?? "не пройдена проверка");
            label.ForeColor = ThemeMuted;
            label.AccessibleDescription = label.Text;
        }

        internal static object DisplayedChoice<T>(BlockState<T> state)
        {
            if (state == null)
            {
                return null;
            }

            if (state.HasApplying)
            {
                return state.Applying;
            }

            if (state.HasConfirmed)
            {
                return state.Confirmed;
            }

            return state.Desired;
        }

        internal static readonly Color ThemeAccent = Color.FromArgb(255, 106, 0);
        internal static readonly Color ThemeBg = Color.FromArgb(20, 20, 20);
        internal static readonly Color ThemeSurface = Color.FromArgb(32, 32, 32);
        internal static readonly Color ThemeControl = Color.FromArgb(48, 48, 48);
        internal static readonly Color ThemeSelectedOff = Color.FromArgb(64, 64, 64);
        internal static readonly Color ThemeText = Color.FromArgb(242, 242, 242);
        internal static readonly Color ThemeMuted = Color.FromArgb(168, 168, 168);
        internal static readonly Color ThemeDanger = Color.FromArgb(232, 80, 64);

        internal static bool IsChoiceMarked(Control control)
        {
            return control != null && (control.BackColor == ThemeAccent || control.BackColor == ThemeSelectedOff);
        }

        internal static void MarkChoiceButtons(Control parent, object current)
        {
            if (parent == null)
            {
                return;
            }

            foreach (Control control in parent.Controls)
            {
                if (control.Tag == null || (!(control is Button) && !(control is TextTile)))
                {
                    continue;
                }

                var selected = current != null && control.Tag.Equals(current);
                StyleChoiceSurface(control, selected);
                if (control.Enabled)
                {
                    control.AccessibleDescription = selected ? control.Text + ", выбран" : control.Text;
                }
            }
        }

        internal static bool SelectedFlag(Control parent)
        {
            if (parent == null)
            {
                return false;
            }

            foreach (Control control in parent.Controls)
            {
                if (IsChoiceMarked(control) && control.Tag is bool)
                {
                    return (bool)control.Tag;
                }
            }

            return false;
        }

        private static object ChoiceTag(object sender)
        {
            var control = sender as Control;
            while (control != null && control.Tag == null)
            {
                control = control.Parent;
            }

            return control == null ? null : control.Tag;
        }

        private static void SetEnabled(Control parent, bool enabled, string reason)
        {
            parent.Enabled = enabled;
            foreach (Control control in parent.Controls)
            {
                control.Enabled = enabled;
                if (!enabled && !string.IsNullOrWhiteSpace(reason))
                {
                    control.AccessibleDescription = reason;
                }
            }
        }

        internal static ApplyState AggregateStates(params ApplyState[] states)
        {
            if (states == null || states.Length == 0)
            {
                return ApplyState.Unknown;
            }

            var allConfirmed = true;
            var applying = false;
            foreach (var state in states)
            {
                if (state == ApplyState.Partial)
                {
                    return ApplyState.Partial;
                }
                if (state == ApplyState.Applying)
                {
                    applying = true;
                }
                if (state != ApplyState.Confirmed)
                {
                    allConfirmed = false;
                }
            }
            return applying ? ApplyState.Applying : (allConfirmed ? ApplyState.Confirmed : ApplyState.Unknown);
        }

        private void RenderOverallStatus()
        {
            if (overallStatus == null)
            {
                return;
            }

            var summary = FirstBlockError() ?? (_noticeError ? _noticeText : null);
            if (string.IsNullOrWhiteSpace(summary) && !string.IsNullOrWhiteSpace(_noticeText) &&
                !string.Equals(_noticeText, "Проверка завершена.", StringComparison.Ordinal))
            {
                summary = _noticeText;
            }

            overallStatus.Text = summary ?? string.Empty;
            overallStatus.ForeColor = (_noticeError || FirstBlockError() != null) ? ThemeDanger : ThemeMuted;
            overallStatus.AccessibleDescription = overallStatus.Text;
        }

        private string FirstBlockError()
        {
            return FirstNonEmpty(
                _coordinator.Fan.LastError,
                _coordinator.PowerPlan.LastError,
                _coordinator.DynamicBoost.LastError,
                _coordinator.Charge.LastError,
                _coordinator.Keyboard.LastError,
                _coordinator.Rear.LastError);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null)
            {
                return null;
            }

            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return null;
        }

        private void TryEnableDarkTitleBar()
        {
            try
            {
                var enabled = 1;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref enabled, 4);
                NativeMethods.DwmSetWindowAttribute(Handle, 19, ref enabled, 4);
            }
            catch (Exception)
            {
            }
        }

        private static class NativeMethods
        {
            [DllImport("dwmapi.dll")]
            internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        }

        private static string DescribeKeyboardStatus(LightingSetting value, bool idleDimmed)
        {
            if (value == null)
            {
                return "состояние не задано";
            }

            if (!value.Enabled)
            {
                return "выключена";
            }

            return idleDimmed
                ? "включена, " + value.Brightness + " % — погашена по бездействию"
                : "включена, " + value.Brightness + " %";
        }

        internal static int StepBrightness(int current, int delta)
        {
            return ClampBrightness(current + delta);
        }

        private void SetBrightnessDisplay(LightingZone zone, int brightness)
        {
            brightness = ClampBrightness(brightness);
            if (zone == LightingZone.Keyboard)
            {
                _keyboardBrightness = brightness;
                keyboardBrightnessValue.Text = brightness + " %";
                keyboardBrightnessValue.AccessibleDescription = "Яркость клавиатуры " + brightness + " %";
            }
            else
            {
                _rearBrightness = brightness;
                rearBrightnessValue.Text = brightness + " %";
                rearBrightnessValue.AccessibleDescription = "Яркость задней подсветки " + brightness + " %";
            }

            RefreshBrightnessButtons();
        }

        private void RefreshBrightnessButtons()
        {
            var keyboard = _capabilities != null && _capabilities.KeyboardAvailable;
            var rear = _capabilities != null && _capabilities.RearAvailable;
            keyboardBrightnessDown.Enabled = keyboard && _keyboardBrightness > 0;
            keyboardBrightnessUp.Enabled = keyboard && _keyboardBrightness < 100;
            rearBrightnessDown.Enabled = rear && _rearBrightness > 0;
            rearBrightnessUp.Enabled = rear && _rearBrightness < 100;
            if (!keyboard && _capabilities != null)
            {
                keyboardBrightnessDown.AccessibleDescription = _capabilities.KeyboardReason;
                keyboardBrightnessUp.AccessibleDescription = _capabilities.KeyboardReason;
            }
            if (!rear && _capabilities != null)
            {
                rearBrightnessDown.AccessibleDescription = _capabilities.RearReason;
                rearBrightnessUp.AccessibleDescription = _capabilities.RearReason;
            }
        }

        private static int ClampBrightness(int value)
        {
            if (value < 0) return 0;
            if (value > 100) return 100;
            return value - value % 10;
        }
    }
}
