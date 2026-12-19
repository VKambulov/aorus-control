using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AorusControl
{
    internal sealed class FanCurveEditorForm : Form
    {
        private readonly string _id;
        private readonly bool _canDelete;
        private readonly TextBox _nameBox;
        private readonly Panel _chart;
        private readonly Label _stackCaption;
        private readonly Button _deleteButton;
        private byte[] _bytes;
        private int _dragIndex = -1;

        internal FanCurveEditorForm(FanProfile profile, bool canDelete)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }

            _id = profile.Id;
            _bytes = profile.Bytes;
            _canDelete = canDelete;

            Text = UiLanguage.Pick("Кривая вентиляторов", "Fan curve");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(760, 680);
            BackColor = MainForm.ThemeBg;
            ForeColor = MainForm.ThemeText;
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(20),
                BackColor = MainForm.ThemeBg
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var nameRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8)
            };
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            var nameLabel = new Label
            {
                Text = UiLanguage.Pick("Имя", "Name"),
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 0),
                ForeColor = MainForm.ThemeMuted
            };
            _nameBox = new TextBox
            {
                Text = profile.Name,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = MainForm.ThemeControl,
                ForeColor = MainForm.ThemeText,
                BorderStyle = BorderStyle.FixedSingle
            };
            nameRow.Controls.Add(nameLabel, 0, 0);
            nameRow.Controls.Add(_nameBox, 1, 0);

            _chart = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = MainForm.ThemeSurface
            };
            _chart.Paint += ChartPaint;
            _chart.MouseDown += ChartMouseDown;
            _chart.MouseMove += ChartMouseMove;
            _chart.MouseUp += ChartMouseUp;
            _stackCaption = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 0, 8),
                ForeColor = MainForm.ThemeText
            };

            const int buttonHeight = 48;
            var deleteWidth = Math.Max(100, TextRenderer.MeasureText(UiLanguage.Pick("Удалить", "Delete"), Font).Width + 24);
            _deleteButton = new Button
            {
                Text = UiLanguage.Pick("Удалить", "Delete"),
                Size = new Size(deleteWidth, buttonHeight),
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = MainForm.ThemeControl,
                ForeColor = MainForm.ThemeText,
                Enabled = canDelete
            };
            _deleteButton.FlatAppearance.BorderSize = 0;
            _deleteButton.Click += DeleteClick;

            var saveWidth = Math.Max(96, TextRenderer.MeasureText(UiLanguage.Pick("Сохранить", "Save"), Font).Width + 24);
            var cancelWidth = Math.Max(96, TextRenderer.MeasureText(UiLanguage.Pick("Отмена", "Cancel"), Font).Width + 24);
            var cancel = new Button
            {
                Text = UiLanguage.Pick("Отмена", "Cancel"),
                DialogResult = DialogResult.Cancel,
                Size = new Size(cancelWidth, buttonHeight),
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = MainForm.ThemeControl,
                ForeColor = MainForm.ThemeText
            };
            cancel.FlatAppearance.BorderSize = 0;

            var save = new Button
            {
                Text = UiLanguage.Pick("Сохранить", "Save"),
                Size = new Size(saveWidth, buttonHeight),
                Margin = new Padding(0),
                FlatStyle = FlatStyle.Flat,
                BackColor = MainForm.ThemeAccent,
                ForeColor = Color.White
            };
            save.FlatAppearance.BorderSize = 0;
            save.Click += SaveClick;

            var buttonRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0)
            };
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttonRow.RowStyles.Add(new RowStyle(SizeType.Absolute, buttonHeight));
            buttonRow.Controls.Add(_deleteButton, 0, 0);
            buttonRow.Controls.Add(cancel, 2, 0);
            buttonRow.Controls.Add(save, 3, 0);

            root.Controls.Add(nameRow, 0, 0);
            root.Controls.Add(_chart, 0, 1);
            root.Controls.Add(_stackCaption, 0, 2);
            root.Controls.Add(buttonRow, 0, 3);
            Controls.Add(root);
            AcceptButton = save;
            CancelButton = cancel;
            RefreshStackCaption();
        }

        internal FanProfile Result { get; private set; }

        internal bool Deleted { get; private set; }

        internal static string FormatPointLabel(byte temperature, byte pwm)
        {
            return temperature + "°C / " + pwm;
        }

        internal static int LargestStackCount(byte[] bytes)
        {
            FanTableSnapshot snapshot;
            string error;
            if (!FanTableSnapshot.TryCreate(bytes, out snapshot, out error))
            {
                return 1;
            }

            var largest = 1;
            var run = 1;
            for (var index = 1; index < snapshot.Points.Count; index++)
            {
                if (SamePoint(snapshot.Points[index], snapshot.Points[index - 1]))
                {
                    run++;
                    if (run > largest)
                    {
                        largest = run;
                    }
                }
                else
                {
                    run = 1;
                }
            }

            return largest;
        }

        internal static string FormatStackCaption(int stackCount)
        {
            if (stackCount > 1)
            {
                return UiLanguage.Pick("В куче ×", "Stack ×") + stackCount + UiLanguage.Pick(". ПКМ по графику — взять одну точку и поставить.", ". Right-click the graph to place one point.");
            }

            return UiLanguage.Pick("Кучи нет. Совместите две точки, затем ПКМ поставит одну из них.", "No stack. Overlap two points, then right-click to place one.");
        }

        private void SaveClick(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_nameBox.Text))
            {
                return;
            }

            Result = new FanProfile(_id, _nameBox.Text.Trim(), _bytes);
            DialogResult = DialogResult.OK;
            Close();
        }

        private void DeleteClick(object sender, EventArgs e)
        {
            if (!_canDelete)
            {
                return;
            }

            Deleted = true;
            DialogResult = DialogResult.Abort;
            Close();
        }

        private void ChartPaint(object sender, PaintEventArgs e)
        {
            FanTableSnapshot snapshot;
            string error;
            if (!FanTableSnapshot.TryCreate(_bytes, out snapshot, out error))
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var plot = PlotBounds();
            using (var grid = new Pen(Color.FromArgb(56, 56, 56)))
            using (var axis = new Pen(MainForm.ThemeMuted))
            using (var line = new Pen(MainForm.ThemeAccent, 2f))
            using (var fill = new SolidBrush(MainForm.ThemeAccent))
            using (var muted = new SolidBrush(MainForm.ThemeMuted))
            using (var label = new SolidBrush(MainForm.ThemeText))
            using (var halo = new SolidBrush(Color.FromArgb(220, 20, 20, 20)))
            using (var tickFont = new Font(Font.FontFamily, 10f))
            using (var pointFont = new Font(Font.FontFamily, 9.5f))
            {
                var temperatures = new[] { 0, 20, 40, 60, 80, 100 };
                var pwms = new[] { 0, 50, 100, 150, 200, (int)FanTableSnapshot.MaxPwm };
                foreach (var temperature in temperatures)
                {
                    var x = plot.Left + plot.Width * temperature / 100f;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                    var tick = temperature + "°C";
                    var size = g.MeasureString(tick, tickFont);
                    g.DrawString(tick, tickFont, muted, x - size.Width / 2f, plot.Bottom + 4);
                }

                foreach (var pwm in pwms)
                {
                    var y = plot.Bottom - plot.Height * pwm / (float)FanTableSnapshot.MaxPwm;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    var tick = pwm.ToString();
                    var size = g.MeasureString(tick, tickFont);
                    g.DrawString(tick, tickFont, muted, plot.Left - size.Width - 4, y - size.Height / 2f);
                }

                g.DrawRectangle(axis, plot);
                g.DrawString("PWM", tickFont, muted, 4, 0);
                var points = new PointF[snapshot.Points.Count];
                for (var index = 0; index < snapshot.Points.Count; index++)
                {
                    points[index] = ToPoint(plot, snapshot.Points[index]);
                }

                if (points.Length > 1)
                {
                    g.DrawLines(line, points);
                }

                for (var index = 0; index < snapshot.Points.Count; index++)
                {
                    if (index > 0 && SamePoint(snapshot.Points[index], snapshot.Points[index - 1]))
                    {
                        continue;
                    }

                    var point = points[index];
                    g.FillEllipse(fill, point.X - 4, point.Y - 4, 8, 8);
                    var text = FormatPointLabel(snapshot.Points[index].Temperature, snapshot.Points[index].Pwm);
                    if (index != _dragIndex && SkipCrowdedLabel(points, index))
                    {
                        continue;
                    }

                    var size = g.MeasureString(text, pointFont);
                    var origin = LabelOrigin(point, plot, size);
                    g.DrawString(text, pointFont, halo, origin.X + 1, origin.Y + 1);
                    g.DrawString(text, pointFont, label, origin.X, origin.Y);
                }
            }
        }

        private void ChartMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                PlacePoint(e.Location);
                return;
            }

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            FanTableSnapshot snapshot;
            string error;
            if (!FanTableSnapshot.TryCreate(_bytes, out snapshot, out error))
            {
                return;
            }

            var plot = PlotBounds();
            var best = -1;
            var bestDistance = 14f * 14f;
            for (var index = 0; index < snapshot.Points.Count; index++)
            {
                var point = ToPoint(plot, snapshot.Points[index]);
                var dx = point.X - e.X;
                var dy = point.Y - e.Y;
                var distance = dx * dx + dy * dy;
                if (distance <= bestDistance)
                {
                    bestDistance = distance;
                    best = index;
                }
            }

            _dragIndex = best;
        }

        private void PlacePoint(Point location)
        {
            var plot = PlotBounds();
            var temperature = (byte)Math.Max(0, Math.Min(100, Math.Round((location.X - plot.Left) * 100.0 / plot.Width)));
            var pwm = (byte)Math.Max(0, Math.Min(FanTableSnapshot.MaxPwm, Math.Round((plot.Bottom - location.Y) * (double)FanTableSnapshot.MaxPwm / plot.Height)));
            byte[] next;
            string error;
            if (FanProfiles.TryPlacePoint(_bytes, temperature, pwm, out next, out error))
            {
                _bytes = next;
                RefreshStackCaption();
                _chart.Invalidate();
            }
        }

        private void ChartMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragIndex < 0)
            {
                return;
            }

            var plot = PlotBounds();
            var temperature = (byte)Math.Max(0, Math.Min(100, Math.Round((e.X - plot.Left) * 100.0 / plot.Width)));
            var pwm = (byte)Math.Max(0, Math.Min(FanTableSnapshot.MaxPwm, Math.Round((plot.Bottom - e.Y) * (double)FanTableSnapshot.MaxPwm / plot.Height)));
            byte[] next;
            string error;
            if (FanProfiles.TryMovePoint(_bytes, _dragIndex, temperature, pwm, out next, out error))
            {
                _bytes = next;
                RefreshStackCaption();
                _chart.Invalidate();
            }
        }

        private void ChartMouseUp(object sender, MouseEventArgs e)
        {
            _dragIndex = -1;
        }

        private static bool SamePoint(FanPoint left, FanPoint right)
        {
            return left.Temperature == right.Temperature && left.Pwm == right.Pwm;
        }

        private static bool SkipCrowdedLabel(PointF[] points, int index)
        {
            for (var previous = 0; previous < index; previous++)
            {
                var dx = points[index].X - points[previous].X;
                var dy = points[index].Y - points[previous].Y;
                if (dx * dx + dy * dy <= 36f * 36f)
                {
                    return true;
                }
            }

            return false;
        }

        private static PointF LabelOrigin(PointF point, Rectangle plot, SizeF size)
        {
            var x = point.X + 6;
            var y = point.Y - size.Height - 2;
            if (x + size.Width > plot.Right - 2)
            {
                x = point.X - size.Width - 6;
            }

            if (y < plot.Top)
            {
                y = point.Y + 6;
            }

            return new PointF(x, y);
        }

        private Rectangle PlotBounds()
        {
            const int left = 56;
            const int top = 28;
            const int right = 28;
            const int bottom = 36;
            return new Rectangle(
                left,
                top,
                Math.Max(40, _chart.ClientSize.Width - left - right),
                Math.Max(40, _chart.ClientSize.Height - top - bottom));
        }

        private void RefreshStackCaption()
        {
            _stackCaption.Text = FormatStackCaption(LargestStackCount(_bytes));
        }

        private static PointF ToPoint(Rectangle plot, FanPoint point)
        {
            var temperature = Math.Min(100, (int)point.Temperature);
            var pwm = Math.Min((int)FanTableSnapshot.MaxPwm, (int)point.Pwm);
            return new PointF(
                plot.Left + plot.Width * temperature / 100f,
                plot.Bottom - plot.Height * pwm / (float)FanTableSnapshot.MaxPwm);
        }
    }
}
