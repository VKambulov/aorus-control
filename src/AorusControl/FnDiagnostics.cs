using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AorusControl
{
    // Temporary, foreground-only HID viewer. No keyboard collection, key records, or setters.
    internal sealed class FnDiagnostics : Form
    {
        private readonly Label _result;
        private bool _registered;
        private static readonly ushort[] Pages = { 0xFF00, 0xFF01, 0xFF02, 0x0C };

        internal FnDiagnostics()
        {
            Text = UiLanguage.Pick("Проверка Fn", "Fn diagnostics");
            Font = new Font("Segoe UI", 10F);
            BackColor = MainForm.ThemeBg;
            ForeColor = MainForm.ThemeText;
            ClientSize = new Size(560, 228);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Padding = new Padding(20);
            ShowInTaskbar = false;
            _result = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = MainForm.ThemeAccent, Text = UiLanguage.Pick("Ожидание сигнала от встроенной клавиатуры…", "Waiting for a signal from the built-in keyboard…") };
            Controls.Add(_result);
            Controls.Add(new Label { Dock = DockStyle.Top, Height = 108,
                Text = UiLanguage.Pick("Нажмите Fn + Esc (турбо), Fn + пробел (свет) или Fn + F12 (AI). Клавиша может сработать на уровне ноутбука.\r\n\r\nЗдесь только проверка сигнала: без назначения действий или записи клавиш. Отсутствие сигнала не означает поломку.", "Press Fn + Esc (turbo), Fn + Space (lighting) or Fn + F12 (AI). The laptop may react directly.\r\n\r\nOnly checks for signals. No key logging or actions assigned. A missing signal does not imply a fault.") });
            var close = new Button { Text = UiLanguage.Pick("Закрыть", "Close"), Dock = DockStyle.Bottom, Height = 36,
                BackColor = MainForm.ThemeControl, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
            Controls.Add(close);
            CancelButton = close;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _registered = Register(Handle);
            if (!_registered) _result.Text = UiLanguage.Pick("Не удалось подключиться к служебным событиям клавиатуры.", "Could not subscribe to keyboard events.");
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_registered) Register(IntPtr.Zero);
            _registered = false;
            base.OnHandleDestroyed(e);
        }

        private static bool Register(IntPtr target)
        {
            var devices = new RawDevice[Pages.Length];
            for (var i = 0; i < devices.Length; i++)
                devices[i] = new RawDevice { Page = Pages[i], Usage = 1, Flags = target == IntPtr.Zero ? 1U : 0U, Target = target };
            return RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(RawDevice)));
        }

        protected override void WndProc(ref Message message)
        {
            if (_registered && message.Msg == KeyboardIdleMonitor.WmInput && ContainsFocus)
            {
                var name = Read(message.LParam);
                if (name != null) _result.Text = DateTime.Now.ToString("HH:mm:ss") + "  ·  " + name;
            }
            base.WndProc(ref message);
        }

        private static string Read(IntPtr input)
        {
            const uint header = 24; // RAWINPUTHEADER on x64.
            var packet = new byte[128];
            uint length = (uint)packet.Length;
            var n = GetRawInputData(input, 0x10000003, packet, ref length, header);
            if (n < header + 12 || n > packet.Length || BitConverter.ToUInt32(packet, 0) != 2 ||
                BitConverter.ToUInt32(packet, 24) != 4 || BitConverter.ToUInt32(packet, 28) != 1) return null;
            var info = new uint[8];
            uint size = info[0] = 32;
            if (GetRawInputDeviceInfo(new IntPtr(BitConverter.ToInt64(packet, 8)), 0x2000000B, info, ref size) != 32 ||
                info[1] != 2) return null;
            return Decode(info[2], info[3], BitConverter.ToUInt32(packet, 32));
        }

        internal static string Decode(uint vid, uint pid, uint report)
        {
            if (vid != 0x0414 || pid != 0x7A3F) return null;
            if (report == 0x88000004) return UiLanguage.Pick("Сигнал выбора режима AI", "AI mode signal");
            if (report == 0x84000004) return UiLanguage.Pick("Сигнал управления вентиляторами", "Fan control signal");
            if ((report & 0x00FFFFFF) == 0x0000A504 || (report & 0x00FFFFFF) == 0x0000A604 ||
                (report & 0x00FFFFFF) == 0x0000A004 || (report & 0x0000FFFF) == 0x00000104)
                return UiLanguage.Pick("Сигнал подсветки клавиатуры", "Keyboard lighting signal");
            return null;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawDevice { internal ushort Page, Usage; internal uint Flags; internal IntPtr Target; }

        [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);
        [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr data, uint command, [Out] byte[] buffer, ref uint length, uint header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, [In, Out] uint[] info, ref uint size);
    }
}
