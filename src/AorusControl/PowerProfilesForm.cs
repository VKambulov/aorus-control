using System;
using System.Drawing;
using System.Windows.Forms;

namespace AorusControl
{
    internal sealed class PowerProfilesForm : Form
    {
        private readonly AppSettings _settings;
        private readonly CheckBox _separate, _resume;
        private readonly ComboBox _common;
        private readonly Column _ac, _dc;
        private readonly TableLayoutPanel _grid;
        private readonly Label _info;
        private readonly bool _simulation;

        internal PowerProfiles Selection { get; private set; }
        internal bool Resume { get { return _resume.Checked; } }
        internal bool ApplyNow { get; private set; }

        internal PowerProfilesForm(AppSettings settings, string[] names, bool simulation)
        {
            _settings = settings;
            _simulation = simulation;
            var model = settings.Profiles ?? PowerProfiles.FromCurrent(settings);
            Text = UiLanguage.Pick("Питание и ThrottleStop", "Power and ThrottleStop");
            Font = new Font("Segoe UI", 10F);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            BackColor = MainForm.ThemeBg;
            ForeColor = MainForm.ThemeText;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(772, 594);
            MinimumSize = new Size(610, 420);
            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            _grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Padding = new Padding(20, 12, 20, 8),
                ColumnCount = 3, RowCount = 12, AutoSize = true, MinimumSize = new Size(680, 0)
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            for (int i = 0; i < 12; i++) _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _separate = Check(UiLanguage.Pick("Разные настройки для сети и батареи", "Separate settings for AC and battery"), model.Separate);
            _resume = Check(UiLanguage.Pick("Применять заново после сна", "Reapply after sleep"), settings.ResumeEnabled);
            Add(_separate, 0, 0, 3);
            Add(Caption(UiLanguage.Pick("Общий ThrottleStop", "Shared ThrottleStop")), 0, 1);
            _common = Dropdown(UiLanguage.Pick("Общий профиль ThrottleStop", "Shared ThrottleStop profile"), names, model.CommonThrottleStop);
            Add(_common, 1, 1, 2);
            Add(Caption(UiLanguage.Pick("СЕТЬ", "AC"), true), 1, 2);
            Add(Caption(UiLanguage.Pick("БАТАРЕЯ", "BATTERY"), true), 2, 2);
            var rows = new[] { "ThrottleStop", UiLanguage.Pick("План Windows", "Power plan"), UiLanguage.Pick("Вентиляторы", "Fans"), "Dynamic Boost", UiLanguage.Pick("Клавиатура", "Keyboard"), UiLanguage.Pick("Задняя подсветка", "Rear light") };
            for (int i = 0; i < rows.Length; i++) Add(Caption(rows[i]), 0, 3 + i);
            _ac = new Column(this, 1, UiLanguage.Pick("Сеть", "AC"), model.Ac ?? SourcePreset.Capture(settings), names);
            _dc = new Column(this, 2, UiLanguage.Pick("Батарея", "Battery"), model.Battery ?? SourcePreset.Capture(settings), names);
            Add(_resume, 0, 9, 3);
            _info = Caption("");
            _info.MaximumSize = new Size(680, 0);
            _info.ForeColor = MainForm.ThemeMuted;
            Add(_info, 0, 10, 3);
            _separate.CheckedChanged += (s, e) => UpdateMode();
            UpdateMode();
            body.Controls.Add(_grid);
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true, WrapContents = false, Padding = new Padding(10, 8, 14, 10)
            };
            var apply = MakeButton(simulation ? UiLanguage.Pick("Проверить выбор", "Check selection") : UiLanguage.Pick("Сохранить и применить", "Save and apply"), true);
            var save = MakeButton(UiLanguage.Pick("Сохранить", "Save"), false);
            var cancel = MakeButton(UiLanguage.Pick("Отмена", "Cancel"), false);
            apply.Click += (s, e) => Submit(true);
            save.Click += (s, e) => Submit(false);
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(apply);
            if (!simulation) buttons.Controls.Add(save);
            else save.Dispose();
            buttons.Controls.Add(cancel);
            CancelButton = cancel;
            Controls.Add(body);
            Controls.Add(buttons);
        }

        private void UpdateMode()
        {
            _common.Enabled = !_separate.Checked;
            _ac.Enable(_separate.Checked);
            _dc.Enable(_separate.Checked);
            _info.Text = (_simulation ? UiLanguage.Pick("Симуляция: без записи. ", "Simulation: no writes. ") : "") +
                (_separate.Checked ? UiLanguage.Pick("При смене питания и запуске применяются эти столбцы, а не ручные изменения в главном окне. ", "At startup and on power changes these columns override manual changes in the main window. ") :
                UiLanguage.Pick("Для обоих источников действуют настройки главного окна и общий профиль. ", "Both sources use the main window settings and the shared profile. ")) +
                UiLanguage.Pick("«Не менять» оставляет выбор самой программе. Для переключения нужен запущенный ThrottleStop 9.7.3. Проверьте лимиты самих профилей и автоматику AC/Battery в ThrottleStop.", "“Keep current” leaves profile selection to ThrottleStop. Switching requires ThrottleStop 9.7.3 running. Check its profile limits and AC/Battery automation.");
        }

        internal PowerProfiles ReadSelection()
        {
            var result = new PowerProfiles
            {
                Separate = _separate.Checked, CommonThrottleStop = _common.SelectedIndex,
                Ac = _ac.Preset(), Battery = _dc.Preset()
            };
            // A first save in shared mode must not create hidden bindings to a custom fan curve.
            if (!result.Separate && _settings.Profiles?.Ac == null)
            {
                result.Ac = null;
                result.Battery = null;
            }
            result.Validate(_settings);
            return result;
        }

        private void Submit(bool apply)
        {
            try
            {
                var result = ReadSelection();
                if (!_simulation && (result.Slot(PowerLineStatus.Online) != 0 || result.Slot(PowerLineStatus.Offline) != 0))
                {
                    using (ThrottleStopProfiles.OpenVerified(_settings.ThrottleStopPath)) { }
                }
                Selection = result;
                ApplyNow = apply;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.GetBaseException().Message + UiLanguage.Pick("\nПуть: ⚙ → Указать ThrottleStop…", "\nPath: ⚙ → Select ThrottleStop…"),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void Add(Control control, int column, int row, int span = 1)
        {
            _grid.Controls.Add(control, column, row);
            if (span != 1) _grid.SetColumnSpan(control, span);
        }

        private static Label Caption(string text, bool accent = false)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(6, 9, 6, 9), ForeColor = accent ? MainForm.ThemeAccent : MainForm.ThemeText };
        }

        private static CheckBox Check(string text, bool value)
        {
            return new CheckBox { Text = text, AutoSize = true, Checked = value, Margin = new Padding(6, 12, 6, 12) };
        }

        private static Button MakeButton(string text, bool primary)
        {
            var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat,
                Padding = new Padding(14, 5, 14, 5), Margin = new Padding(4),
                BackColor = primary ? MainForm.ThemeAccent : MainForm.ThemeControl,
                ForeColor = primary ? MainForm.ThemeBg : MainForm.ThemeText };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private static ComboBox Dropdown(string label, string[] items, int selected)
        {
            var box = new ComboBox { AccessibleName = label, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(6, 7, 6, 7),
                BackColor = MainForm.ThemeControl, ForeColor = MainForm.ThemeText };
            box.Items.AddRange(items);
            box.SelectedIndex = selected;
            return box;
        }

        private sealed class Column
        {
            private readonly ComboBox _ts, _plan, _fan, _boost, _keyboard, _rear;
            private readonly string[] _ids;

            internal Column(PowerProfilesForm owner, int col, string source, SourcePreset preset, string[] names)
            {
                var curves = owner._settings.FanProfiles;
                var fanNames = new string[4 + curves.Count];
                _ids = new string[fanNames.Length];
                for (int i = 0; i < 4; i++) fanNames[i] = MainForm.FanModeName((FanMode)i);
                var fanIndex = (int)Enum.Parse(typeof(FanMode), preset.Fan);
                for (int i = 0; i < curves.Count; i++)
                {
                    _ids[4 + i] = curves[i].Id;
                    fanNames[4 + i] = UiLanguage.Pick("Кривая: ", "Curve: ") + curves[i].Name;
                    if (curves[i].Id == preset.CurveId) fanIndex = 4 + i;
                }
                var plans = new string[5];
                plans[0] = UiLanguage.Pick("Не менять", "Keep current");
                for (int i = 0; i < 4; i++) plans[i + 1] = MainForm.PowerPlanShortName((PowerPlanMode)i);
                var light = new string[11];
                light[0] = UiLanguage.Pick("Выкл.", "Off");
                for (int i = 1; i <= 10; i++) light[i] = i * 10 + " %";
                _ts = Dropdown(source + ": ThrottleStop", names, preset.ThrottleStop);
                _plan = Dropdown(source + ": Windows", plans, preset.Plan == null ? 0 : 1 + (int)Enum.Parse(typeof(PowerPlanMode), preset.Plan));
                _fan = Dropdown(source + UiLanguage.Pick(": вентиляторы", ": fans"), fanNames, fanIndex);
                _boost = Dropdown(source + ": Dynamic Boost", new[] { UiLanguage.Pick("Выкл.", "Off"), UiLanguage.Pick("Вкл.", "On") }, preset.Boost.Value ? 1 : 0);
                _keyboard = Dropdown(source + UiLanguage.Pick(": клавиатура", ": keyboard"), light, preset.Keyboard.Value / 10);
                _rear = Dropdown(source + UiLanguage.Pick(": задняя подсветка", ": rear light"), light, preset.Rear.Value / 10);
                int row = 3;
                foreach (var combo in new[] { _ts, _plan, _fan, _boost, _keyboard, _rear }) owner.Add(combo, col, row++);
            }

            internal void Enable(bool enabled)
            {
                foreach (var combo in new[] { _ts, _plan, _fan, _boost, _keyboard, _rear }) combo.Enabled = enabled;
            }

            internal SourcePreset Preset()
            {
                return new SourcePreset
                {
                    Fan = ((FanMode)Math.Min(4, _fan.SelectedIndex)).ToString(),
                    CurveId = _ids[_fan.SelectedIndex],
                    Plan = _plan.SelectedIndex == 0 ? null : ((PowerPlanMode)(_plan.SelectedIndex - 1)).ToString(),
                    ThrottleStop = _ts.SelectedIndex, Boost = _boost.SelectedIndex == 1,
                    Keyboard = _keyboard.SelectedIndex * 10, Rear = _rear.SelectedIndex * 10
                };
            }
        }
    }
}
