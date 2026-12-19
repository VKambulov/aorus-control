using System;
using System.Drawing;
using System.Windows.Forms;

namespace AorusControl
{
    internal sealed partial class MainForm
    {
        private TableLayoutPanel rootLayout;
        private Label dryRunBanner;
        private TableLayoutPanel cardsLayout;
        private TableLayoutPanel statusCard;
        private Label cpuTempValue;
        private Label cpuLoadValue;
        private Label gpuTempValue;
        private Label gpuLoadValue;
        private Label fanPercentValue;
        private Label fanRpmValue;
        private Label memoryValue;
        private Label memoryLoadValue;
        private TableLayoutPanel fansCard;
        private TableLayoutPanel fanButtons;
        private Label fanStatus;
        private TableLayoutPanel powerCard;
        private TableLayoutPanel powerPlanButtons;
        private TableLayoutPanel dynamicBoostButtons;
        private TableLayoutPanel chargeButtons;
        private Label powerStatus;
        private Panel keyboardCard;
        private TableLayoutPanel keyboardEnableButtons;
        private Control keyboardBrightness;
        private TextTile keyboardBrightnessDown;
        private TextTile keyboardBrightnessValue;
        private TextTile keyboardBrightnessUp;
        private TableLayoutPanel keyboardIdleButtons;
        private Label keyboardStatus;
        private Panel rearCard;
        private TableLayoutPanel rearEnableButtons;
        private Control rearBrightness;
        private TextTile rearBrightnessDown;
        private TextTile rearBrightnessValue;
        private TextTile rearBrightnessUp;
        private Label rearStatus;
        private TableLayoutPanel footerLayout;
        private Label overallStatus;
        private Button retryButton;
        private Button settingsButton;
        private ContextMenuStrip settingsMenu;
        private ToolStripMenuItem autostartMenuItem;
        private ToolStripMenuItem launchThrottleStopMenuItem;
        private ToolStripMenuItem pickThrottleStopMenuItem;

        private void InitializeComponent()
        {
            SuspendLayout();
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
            Text = "AORUS Control";
            BackColor = ThemeBg;
            ForeColor = ThemeText;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1040, 600);
            ClientSize = new Size(1120, 740);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            rootLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 8, 24, 8),
                ColumnCount = 1,
                RowCount = 3,
                BackColor = ThemeBg
            };
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            dryRunBanner = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Height = 28,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(64, 40, 8),
                ForeColor = ThemeAccent,
                Text = UiLanguage.Pick("DRY RUN — симуляция, оборудование и реестр не изменяются", "DRY RUN — simulation, no hardware or registry changes"),
                Visible = false,
                AccessibleName = UiLanguage.Pick("Режим симуляции", "Simulation"),
                AccessibleDescription = UiLanguage.Pick("DRY RUN — симуляция, оборудование и реестр не изменяются", "DRY RUN — simulation, no hardware or registry changes")
            };

            cardsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                RowCount = 3,
                BackColor = ThemeBg,
                TabIndex = 0
            };
            cardsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            cardsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            cardsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cardsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cardsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            statusCard = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = ThemeSurface,
                Padding = new Padding(18, 6, 18, 6),
                Margin = new Padding(0, 0, 0, 4),
                AccessibleName = UiLanguage.Pick("Состояние", "Status")
            };
            for (var i = 0; i < 4; i++) statusCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            statusCard.Controls.Add(StatusTile("CPU", out cpuTempValue, out cpuLoadValue), 0, 0);
            statusCard.Controls.Add(StatusTile("GPU", out gpuTempValue, out gpuLoadValue), 1, 0);
            statusCard.Controls.Add(StatusTile(UiLanguage.Pick("Вентиляторы", "Fans"), out fanPercentValue, out fanRpmValue), 2, 0);
            statusCard.Controls.Add(StatusTile(UiLanguage.Pick("ОЗУ", "RAM"), out memoryValue, out memoryLoadValue), 3, 0);

            fansCard = Section(UiLanguage.Pick("Вентиляторы", "Fans"), UiLanguage.Pick("Насколько сильно дуют кулеры", "Fan speed"));
            fansCard.AutoSize = true;
            fansCard.Margin = new Padding(0, 0, 8, 6);
            fanButtons = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = 116,
                ColumnCount = 4,
                RowCount = 2,
                BackColor = ThemeSurface,
                Margin = new Padding(0, 0, 0, 6)
            };
            for (var column = 0; column < 4; column++)
            {
                fanButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            }
            fanButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            fanButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            fanStatus = HintLabel(UiLanguage.Pick("Состояние вентиляторов", "Fan status"));
            fansCard.Controls.Add(fanButtons, 0, 2);
            fansCard.Controls.Add(fanStatus, 0, 3);

            powerCard = Section(UiLanguage.Pick("Питание", "Power"), UiLanguage.Pick("План Windows, видеокарта и предел зарядки", "Windows power plan, GPU and charge limit"));
            powerCard.Dock = DockStyle.Fill;
            powerCard.Margin = new Padding(8, 0, 0, 6);
            var powerStack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 7, BackColor = ThemeSurface };
            for (var row = 0; row < 7; row++)
            {
                powerStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            powerStack.Controls.Add(FieldLabel(UiLanguage.Pick("План Windows", "Power plan")), 0, 0);
            powerPlanButtons = SegmentRow(4);
            powerPlanButtons.TabIndex = 0;
            AddEqualChoiceButton(powerPlanButtons, PowerPlanShortName(PowerPlanMode.PowerSaver), PowerPlanMode.PowerSaver, PowerPlanClick, 0);
            AddEqualChoiceButton(powerPlanButtons, PowerPlanShortName(PowerPlanMode.Balanced), PowerPlanMode.Balanced, PowerPlanClick, 1);
            AddEqualChoiceButton(powerPlanButtons, PowerPlanShortName(PowerPlanMode.HighPerformance), PowerPlanMode.HighPerformance, PowerPlanClick, 2);
            AddEqualChoiceButton(powerPlanButtons, PowerPlanShortName(PowerPlanMode.UltimatePerformance), PowerPlanMode.UltimatePerformance, PowerPlanClick, 3);
            powerStack.Controls.Add(FieldLabel("NVIDIA Dynamic Boost"), 0, 2);
            dynamicBoostButtons = SegmentRow(2);
            dynamicBoostButtons.TabIndex = 1;
            AddEqualChoiceButton(dynamicBoostButtons, UiLanguage.Pick("Выкл", "Off"), false, DynamicBoostClick, 0);
            AddEqualChoiceButton(dynamicBoostButtons, UiLanguage.Pick("Вкл", "On"), true, DynamicBoostClick, 1);
            powerStack.Controls.Add(FieldLabel(UiLanguage.Pick("Заряд батареи", "Charge limit")), 0, 4);
            chargeButtons = SegmentRow(3);
            chargeButtons.TabIndex = 2;
            AddEqualChoiceButton(chargeButtons, ChargeLimitName(ChargeLimit.Full), ChargeLimit.Full, ChargeButtonClick, 0);
            AddEqualChoiceButton(chargeButtons, ChargeLimitName(ChargeLimit.Balanced), ChargeLimit.Balanced, ChargeButtonClick, 1);
            AddEqualChoiceButton(chargeButtons, ChargeLimitName(ChargeLimit.Lifespan), ChargeLimit.Lifespan, ChargeButtonClick, 2);
            powerStatus = HintLabel(UiLanguage.Pick("Состояние питания и зарядки", "Power and charging status"));
            powerStack.Controls.Add(powerPlanButtons, 0, 1);
            powerStack.Controls.Add(dynamicBoostButtons, 0, 3);
            powerStack.Controls.Add(chargeButtons, 0, 5);
            powerStack.Controls.Add(powerStatus, 0, 6);
            powerCard.Controls.Add(powerStack);

            var keyboardLighting = Section(UiLanguage.Pick("Клавиатура", "Keyboard"), UiLanguage.Pick("Только белый цвет", "White only"));
            keyboardLighting.Dock = DockStyle.Fill;
            keyboardLighting.Margin = new Padding(0, 0, 8, 0);
            BrightnessControls(
                UiLanguage.Pick("Яркость клавиатуры", "Keyboard brightness"),
                KeyboardBrightnessDownClick,
                KeyboardBrightnessUpClick,
                out keyboardBrightnessDown,
                out keyboardBrightnessValue,
                out keyboardBrightnessUp);
            BrightnessControls(
                UiLanguage.Pick("Яркость задней подсветки", "Rear light brightness"),
                RearBrightnessDownClick,
                RearBrightnessUpClick,
                out rearBrightnessDown,
                out rearBrightnessValue,
                out rearBrightnessUp);
            keyboardBrightness = keyboardBrightnessValue;
            rearBrightness = rearBrightnessValue;
            keyboardCard = LightingLine(
                UiLanguage.Pick("Белая подсветка клавиатуры", "White keyboard lighting"),
                KeyboardEnabledClick,
                out keyboardEnableButtons,
                keyboardBrightnessDown,
                keyboardBrightnessValue,
                keyboardBrightnessUp);
            rearCard = LightingLine(
                UiLanguage.Pick("Белая задняя подсветка", "White rear light"),
                RearEnabledClick,
                out rearEnableButtons,
                rearBrightnessDown,
                rearBrightnessValue,
                rearBrightnessUp);
            keyboardIdleButtons = SegmentRow(2);
            AddEqualChoiceButton(keyboardIdleButtons, UiLanguage.Pick("Выкл", "Off"), false, KeyboardIdleOffClick, 0);
            AddEqualChoiceButton(keyboardIdleButtons, UiLanguage.Pick("Вкл", "On"), true, KeyboardIdleOffClick, 1);
            keyboardStatus = HintLabel(UiLanguage.Pick("Состояние подсветки клавиатуры", "Keyboard lighting status"));
            rearStatus = HintLabel(UiLanguage.Pick("Состояние задней подсветки", "Rear light status"));
            keyboardLighting.Controls.Add(keyboardCard);
            keyboardLighting.Controls.Add(FieldLabel(UiLanguage.Pick("Гасить без нажатий 1 мин", "Turn off after 1 min idle")));
            keyboardLighting.Controls.Add(keyboardIdleButtons);
            keyboardLighting.Controls.Add(keyboardStatus);

            var rearLighting = Section(UiLanguage.Pick("Задняя панель", "Rear light"), UiLanguage.Pick("Только белый цвет", "White only"));
            rearLighting.Dock = DockStyle.Fill;
            rearLighting.Margin = new Padding(8, 0, 0, 0);
            rearLighting.Controls.Add(rearCard);
            rearLighting.Controls.Add(rearStatus);

            cardsLayout.Controls.Add(statusCard, 0, 0);
            cardsLayout.SetColumnSpan(statusCard, 2);
            cardsLayout.Controls.Add(fansCard, 0, 1);
            cardsLayout.Controls.Add(powerCard, 1, 1);
            cardsLayout.Controls.Add(keyboardLighting, 0, 2);
            cardsLayout.Controls.Add(rearLighting, 1, 2);

            footerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 0),
                BackColor = ThemeBg,
                TabIndex = 1
            };
            footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40F));
            footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40F));
            footerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            retryButton = IconButton("↻", UiLanguage.Pick("Проверить оборудование", "Check hardware"));
            retryButton.Dock = DockStyle.Fill;
            retryButton.Click += RetryButtonClick;
            overallStatus = StatusLabel(string.Empty, UiLanguage.Pick("Общее состояние", "Overall status"));
            overallStatus.MinimumSize = new Size(120, 24);
            overallStatus.Dock = DockStyle.Fill;
            overallStatus.TextAlign = ContentAlignment.MiddleLeft;
            settingsButton = IconButton("⚙", UiLanguage.Pick("Настройки", "Settings"));
            settingsButton.Dock = DockStyle.Fill;
            settingsButton.Click += SettingsButtonClick;
            settingsMenu = new ContextMenuStrip();
            autostartMenuItem = new ToolStripMenuItem(UiLanguage.Pick("Запускать с Windows", "Start with Windows"));
            autostartMenuItem.Click += SettingsAutostartClick;
            launchThrottleStopMenuItem = new ToolStripMenuItem(UiLanguage.Pick("Запускать ThrottleStop при старте", "Launch ThrottleStop on startup"));
            launchThrottleStopMenuItem.Click += SettingsLaunchThrottleStopClick;
            pickThrottleStopMenuItem = new ToolStripMenuItem(UiLanguage.Pick("Указать ThrottleStop…", "Select ThrottleStop…"));
            pickThrottleStopMenuItem.Click += SettingsPickThrottleStopClick;
            settingsMenu.Items.Add(UiLanguage.Pick("Питание и ThrottleStop…", "Power and ThrottleStop…"), null, ProfilesClick);
            settingsMenu.Items.Add(UiLanguage.Pick("Проверка Fn…", "Fn diagnostics…"), null, (sender, args) =>
            {
                if (_dryRun) return;
                using (var check = new FnDiagnostics()) check.ShowDialog(this);
            }).Enabled = !_dryRun;
            settingsMenu.Items.Add(new ToolStripSeparator());
            settingsMenu.Items.Add(autostartMenuItem);
            settingsMenu.Items.Add(launchThrottleStopMenuItem);
            settingsMenu.Items.Add(pickThrottleStopMenuItem);
            settingsMenu.Items.Add(UiLanguage.Menu(_dryRun));
            footerLayout.Controls.Add(retryButton, 0, 0);
            footerLayout.Controls.Add(overallStatus, 1, 0);
            footerLayout.Controls.Add(settingsButton, 2, 0);

            rootLayout.Controls.Add(dryRunBanner, 0, 0);
            var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = ThemeBg };
            viewport.Controls.Add(cardsLayout);
            viewport.Resize += (sender, args) =>
            {
                var minHeight = (int)Math.Ceiling(635 * Font.Height / 17.0);
                cardsLayout.Height = Math.Max(viewport.ClientSize.Height, minHeight);
            };
            rootLayout.Controls.Add(viewport, 0, 1);
            rootLayout.Controls.Add(footerLayout, 0, 2);
            Controls.Add(rootLayout);
            ResumeLayout(true);
        }

        private static TableLayoutPanel Section(string title, string subtitle)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 8,
                BackColor = ThemeSurface,
                Padding = new Padding(18, 8, 18, 8),
                Margin = new Padding(0, 0, 0, 6)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (var row = 0; row < panel.RowCount; row++)
            {
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            panel.Controls.Add(new Label
            {
                Text = title,
                AutoSize = true,
                ForeColor = ThemeText,
                Margin = new Padding(0, 0, 0, string.IsNullOrEmpty(subtitle) ? 6 : 1),
                Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold)
            }, 0, 0);
            if (!string.IsNullOrEmpty(subtitle))
            {
                panel.Controls.Add(new Label
                {
                    Text = subtitle,
                    AutoSize = true,
                    ForeColor = ThemeMuted,
                    Margin = new Padding(0, 0, 0, 6)
                }, 0, 1);
            }
            return panel;
        }

        private static Label FieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = ThemeMuted,
                Margin = new Padding(0, 2, 0, 1)
            };
        }

        private static Label HintLabel(string accessibleName)
        {
            return new Label
            {
                Text = string.Empty,
                AutoSize = true,
                MaximumSize = new Size(480, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ThemeMuted,
                Margin = new Padding(0, 2, 0, 0),
                AccessibleName = accessibleName
            };
        }

        private static TableLayoutPanel LightingLine(
            string accessibleName,
            System.EventHandler click,
            out TableLayoutPanel buttons,
            Control downButton,
            Control valueLabel,
            Control upButton)
        {
            buttons = SegmentRow(5);
            buttons.Dock = DockStyle.Top;
            buttons.Height = 48;
            buttons.AccessibleName = accessibleName;
            AddLightingTile(buttons, UiLanguage.Pick("Выкл", "Off"), false, click, 0);
            AddLightingTile(buttons, UiLanguage.Pick("Вкл", "On"), true, click, 1);
            valueLabel.AutoSize = false;
            valueLabel.Dock = DockStyle.Fill;
            valueLabel.BackColor = ThemeControl;
            valueLabel.ForeColor = ThemeText;
            AddSegmentCell(buttons, downButton, 2);
            AddSegmentCell(buttons, valueLabel, 3);
            AddSegmentCell(buttons, upButton, 4);
            return buttons;
        }

        private static TextTile AddLightingTile(TableLayoutPanel panel, string text, object tag, System.EventHandler handler, int column)
        {
            var tile = new TextTile
            {
                Text = text,
                Tag = tag,
                TabIndex = column,
                AccessibleName = text,
                AccessibleDescription = text
            };
            if (handler != null)
            {
                tile.Click += handler;
            }

            StyleChoiceSurface(tile, false);
            AddSegmentCell(panel, tile, column);
            return tile;
        }

        private static void AddSegmentCell(TableLayoutPanel panel, Control control, int column)
        {
            control.AutoSize = false;
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(column == 0 ? 0 : 4, 0, 0, 0);
            var button = control as Button;
            if (button != null)
            {
                button.TextAlign = ContentAlignment.MiddleCenter;
            }

            var label = control as Label;
            if (label != null)
            {
                label.TextAlign = ContentAlignment.MiddleCenter;
            }

            panel.Controls.Add(control, column, 0);
        }

        private static TableLayoutPanel SegmentRow(int columns)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Height = 48,
                Margin = new Padding(0, 0, 0, 4),
                ColumnCount = columns,
                RowCount = 1
            };
            for (var column = 0; column < columns; column++)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / columns));
            }

            return row;
        }

        private static Button AddEqualChoiceButton(TableLayoutPanel panel, string text, object tag, System.EventHandler handler, int column)
        {
            var button = ActionButton(text, text);
            button.AutoSize = false;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(column == 0 ? 0 : 4, 0, 0, 0);
            button.TabIndex = column;
            button.Tag = tag;
            button.Click += handler;
            StyleChoiceButton(button, false);
            panel.Controls.Add(button, column, 0);
            return button;
        }

        private static Button IconButton(string text, string accessibleName)
        {
            var button = ActionButton(text, accessibleName);
            button.AutoSize = false;
            button.MinimumSize = new Size(36, 36);
            button.MaximumSize = new Size(36, 36);
            button.Size = new Size(36, 36);
            button.Margin = new Padding(0);
            button.Font = new Font("Segoe UI Symbol", 11F);
            button.TextAlign = ContentAlignment.MiddleCenter;
            return button;
        }

        private static Button ActionButton(string text, string accessibleName)
        {
            var button = new ChoiceButton
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(40, 40),
                Margin = new Padding(4, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleCenter,
                AccessibleName = accessibleName,
                AccessibleDescription = accessibleName,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                BackColor = ThemeControl,
                ForeColor = ThemeText
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 56, 56);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(36, 36, 36);
            return button;
        }

        private static void BrightnessControls(
            string accessibleName,
            System.EventHandler downHandler,
            System.EventHandler upHandler,
            out TextTile downButton,
            out TextTile valueLabel,
            out TextTile upButton)
        {
            downButton = new TextTile
            {
                Text = "−",
                MinimumSize = new Size(40, 40),
                AccessibleName = accessibleName + UiLanguage.Pick(": меньше", ": decrease"),
                AccessibleDescription = accessibleName + UiLanguage.Pick(": меньше", ": decrease"),
                TabIndex = 0
            };
            downButton.Click += downHandler;
            valueLabel = new TextTile
            {
                Text = "0 %",
                MinimumSize = new Size(48, 40),
                AccessibleName = accessibleName,
                AccessibleDescription = accessibleName
            };
            upButton = new TextTile
            {
                Text = "+",
                MinimumSize = new Size(40, 40),
                AccessibleName = accessibleName + UiLanguage.Pick(": больше", ": increase"),
                AccessibleDescription = accessibleName + UiLanguage.Pick(": больше", ": increase"),
                TabIndex = 1
            };
            upButton.Click += upHandler;
        }

        private static Label StatusLabel(string text, string accessibleName)
        {
            var label = new Label
            {
                Text = text,
                AutoEllipsis = true,
                AutoSize = false,
                Dock = DockStyle.Fill,
                MinimumSize = new Size(120, 24),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ThemeMuted,
                AccessibleName = accessibleName,
                UseCompatibleTextRendering = false
            };
            return label;
        }

        private static TableLayoutPanel StatusTile(string name, out Label value, out Label detail)
        {
            var tile = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = ThemeSurface,
                Margin = new Padding(0),
                AccessibleName = name
            };
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            var stack = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = ThemeSurface,
                Margin = new Padding(0)
            };
            stack.Controls.Add(new Label
            {
                Text = name,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.25F),
                Margin = new Padding(0, 0, 0, 2)
            }, 0, 0);
            value = new Label
            {
                Text = "—",
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                MinimumSize = new Size(72, 28),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI Semibold", 18F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 2)
            };
            detail = new Label
            {
                Text = "—",
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 9F),
                Margin = new Padding(0)
            };
            stack.Controls.Add(value, 0, 1);
            stack.Controls.Add(detail, 0, 2);
            tile.Controls.Add(stack, 1, 0);
            return tile;
        }

    }

    internal class ChoiceButton : Button
    {
        private readonly Label caption;

        public ChoiceButton()
        {
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            TextAlign = ContentAlignment.MiddleCenter;
            UseCompatibleTextRendering = false;
            Padding = Padding.Empty;
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,
                true);
            UpdateStyles();
            caption = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                ForeColor = ForeColor,
                Padding = Padding.Empty
            };
            caption.Click += CaptionActivate;
            Controls.Add(caption);
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value;
                if (caption != null)
                {
                    caption.Text = value;
                }
            }
        }

        internal bool HasUserPaint
        {
            get { return GetStyle(ControlStyles.UserPaint); }
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            if (caption != null)
            {
                caption.ForeColor = ForeColor;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var back = ClientRectangle.Contains(PointToClient(Control.MousePosition))
                ? FlatAppearance.MouseOverBackColor
                : BackColor;
            using (var brush = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        private void CaptionActivate(object sender, EventArgs e)
        {
            PerformClick();
        }
    }

    internal class CenteredLabel : Label
    {
        public CenteredLabel()
        {
            AutoSize = false;
            Dock = DockStyle.Fill;
            TextAlign = ContentAlignment.MiddleCenter;
            UseCompatibleTextRendering = false;
            Padding = Padding.Empty;
        }
    }

    internal class TextTile : Panel
    {
        private readonly Label caption;

        public TextTile()
        {
            Height = 48;
            Dock = DockStyle.Fill;
            AutoSize = false;
            Padding = Padding.Empty;
            BackColor = MainForm.ThemeControl;
            ForeColor = MainForm.ThemeText;
            caption = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                ForeColor = ForeColor,
                Padding = Padding.Empty
            };
            caption.Click += CaptionActivate;
            Controls.Add(caption);
        }

        public override string Text
        {
            get { return caption != null ? caption.Text : base.Text; }
            set
            {
                base.Text = value;
                if (caption != null)
                {
                    caption.Text = value;
                }
            }
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            if (caption != null)
            {
                caption.ForeColor = ForeColor;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var brush = new SolidBrush(BackColor))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        private void CaptionActivate(object sender, EventArgs e)
        {
            OnClick(e);
        }
    }
}
