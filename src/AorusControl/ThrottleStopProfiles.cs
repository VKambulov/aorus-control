using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AorusControl
{
    // A private UI contract, not a command-line interface. Never send global keys or edit TS's INI.
    internal static class ThrottleStopProfiles
    {
        // SHA-256 of the verified TechPowerUp LLC signed x64 build (9.7.3.0).
        private const string KnownBuild = "52D86D3D0EC54D3B2F4FB7BD87DD44111EB770719AF03AED3071935A62312BA2";
        private const int FirstRadio = 1088;
        private const uint GetCheck = 0x00F0, Click = 0x00F5;

        internal static bool LocalPath(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && path.Length > 3 && path[1] == ':' && path[2] == '\\' &&
                    string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(path), ThrottleStopLaunch.FileName, StringComparison.OrdinalIgnoreCase) &&
                    new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Fixed;
            }
            catch { return false; }
        }

        // Hold the file open against replacement until launch / button verification completes.
        internal static FileStream OpenVerified(string path)
        {
            if (!LocalPath(path)) throw new InvalidOperationException(UiLanguage.Pick("Нужен локальный ThrottleStop.exe.", "Select a local ThrottleStop.exe."));
            for (var item = path; item != null; item = Path.GetDirectoryName(item))
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(UiLanguage.Pick("Используйте локальный путь без ссылок.", "Use a local path without links."));
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                using (var sha = SHA256.Create())
                {
                    if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") != KnownBuild)
                        throw new InvalidOperationException(UiLanguage.Pick("Неизвестная сборка ThrottleStop. Нужна проверенная 9.7.3.", "Unrecognized ThrottleStop build. Verified version 9.7.3 required."));
                }
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }

        internal static string[] Names(string path)
        {
            var names = new[] { UiLanguage.Pick("Не менять", "Keep current"), "1", "2", "3", "4" };
            if (!LocalPath(path)) return names;
            try
            {
                using (OpenVerified(path))
                {
                    var ini = Path.ChangeExtension(path, ".ini");
                    if (!File.Exists(ini) || new FileInfo(ini).Length > 1048576 ||
                        (File.GetAttributes(ini) & FileAttributes.ReparsePoint) != 0) return names;
                    foreach (var line in File.ReadLines(ini, Encoding.Default))
                        for (var i = 1; i <= 4; i++)
                        {
                            var key = "ProfileName" + i + "=";
                            if (!line.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
                            var label = line.Substring(key.Length).Trim();
                            if (label.Length > 0) names[i] = i + " · " + label.Substring(0, Math.Min(40, label.Length));
                        }
                }
            }
            catch { /* Numbers remain authoritative. */ }
            return names;
        }

        internal static OperationResult Select(int slot, Func<int> read, Action<int> click, Func<bool> allowed)
        {
            PowerProfiles.CheckSlot(slot);
            if (slot == 0) return new OperationResult(true, false, null);
            bool sent = false;
            try
            {
                var current = read();
                if (current < 1 || current > 4) throw new InvalidOperationException(UiLanguage.Pick("Активный профиль не определён.", "Could not identify the active profile."));
                if (current == slot) return new OperationResult(true, false, null);
                if (!allowed()) throw new InvalidOperationException(UiLanguage.Pick("Условия изменились. Переключение отменено.", "Conditions changed. Switch cancelled."));
                sent = true;
                click(slot);
                if (read() != slot) throw new InvalidOperationException(UiLanguage.Pick("Выбор профиля не подтверждён.", "Profile selection not confirmed."));
                return new OperationResult(true, true, null);
            }
            catch (Exception e)
            {
                return new OperationResult(false, sent, "ThrottleStop: " + e.GetBaseException().Message);
            }
        }

        internal static Task<OperationResult> Apply(string path, int slot, Func<bool> current)
        {
            return Task.Run(() =>
            {
                if (slot == 0) return new OperationResult(true, false, null);
                using (OpenVerified(path))
                {
                    var clock = Stopwatch.StartNew();
                    while (current() && clock.ElapsedMilliseconds < 10000)
                    {
                        var processes = Process.GetProcessesByName("ThrottleStop");
                        try
                        {
                            if (processes.Length > 1) throw new InvalidOperationException(UiLanguage.Pick("Несколько экземпляров ThrottleStop.", "Multiple ThrottleStop instances."));
                            if (processes.Length == 1)
                            {
                                var ts = processes[0];
                                if (!string.Equals(ts.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidOperationException(UiLanguage.Pick("Выбран другой путь к ThrottleStop.", "ThrottleStop path mismatch."));
                                var root = FindDialog(ts.Id);
                                if (root != IntPtr.Zero && GetDlgItem(root, FirstRadio + 3) != IntPtr.Zero && IsWindowEnabled(root))
                                {
                                    return Select(slot, () => ActiveSlot(root, ts.Id),
                                        n => Send(root, ts.Id, n, Click),
                                        () => Hardware.DeviceDiscovery.NoConflict() && !ts.HasExited && current());
                                }
                            }
                        }
                        finally { foreach (var process in processes) process.Dispose(); }
                        Thread.Sleep(150);
                    }
                    return new OperationResult(false, false, UiLanguage.Pick("ThrottleStop недоступен. Проверьте путь и автозапуск.", "ThrottleStop unavailable. Check its path and startup settings."));
                }
            });
        }

        private static IntPtr FindDialog(int pid)
        {
            var result = IntPtr.Zero;
            int count = 0;
            EnumWindows((hwnd, data) =>
            {
                int owner;
                GetWindowThreadProcessId(hwnd, out owner);
                if (owner != pid || ClassName(hwnd) != "#32770") return true;
                var title = new StringBuilder(128);
                GetWindowText(hwnd, title, title.Capacity);
                if (title.ToString() == "ThrottleStop 9.7.3") { count++; result = hwnd; }
                return true;
            }, IntPtr.Zero);
            return count == 1 ? result : IntPtr.Zero;
        }

        private static string ClassName(IntPtr handle)
        {
            var text = new StringBuilder(64);
            GetClassName(handle, text, text.Capacity);
            return text.ToString();
        }

        private static int ActiveSlot(IntPtr root, int pid)
        {
            int active = 0;
            for (var n = 1; n <= 4; n++)
            {
                var state = Send(root, pid, n, GetCheck);
                if (state == 0) continue;
                if (state != 1 || active != 0) return 0;
                active = n;
            }
            return active;
        }

        private static int Send(IntPtr root, int pid, int slot, uint message)
        {
            int owner;
            var radio = GetDlgItem(root, FirstRadio + slot - 1);
            GetWindowThreadProcessId(radio, out owner);
            if (radio == IntPtr.Zero || owner != pid || !IsWindowEnabled(root) || !IsWindowEnabled(radio) ||
                GetParent(radio) != root || ClassName(radio) != "Button" || (GetWindowLong(radio, -16) & 15) != 9)
                throw new InvalidOperationException(UiLanguage.Pick("Неизвестный интерфейс ThrottleStop.", "Unrecognized ThrottleStop interface."));
            UIntPtr result;
            if (SendMessageTimeout(radio, message, IntPtr.Zero, IntPtr.Zero, 0x23, 750, out result) == IntPtr.Zero)
                throw new InvalidOperationException(UiLanguage.Pick("Нет ответа от ThrottleStop.", "ThrottleStop did not respond."));
            return (int)result.ToUInt64();
        }

        private delegate bool EnumProc(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr window, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out UIntPtr result);
    }
}
