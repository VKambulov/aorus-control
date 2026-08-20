using System;
using System.Runtime.InteropServices;

namespace AorusControl
{
    internal enum KeyboardIdleAction
    {
        None,
        Dim,
        Restore
    }

    internal static class KeyboardIdleMonitor
    {
        internal const int WmInput = 0x00FF;
        internal static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);
        internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

        private const int RidEvInputSink = 0x00000100;
        private const int RidEvRemove = 0x00000001;
        private const ushort HidUsagePageGeneric = 0x01;
        private const ushort HidUsageKeyboard = 0x06;

        private static int _lastActivityTick = Environment.TickCount;

        internal static KeyboardIdleAction Decide(bool idleOffEnabled, bool keyboardLit, bool dimmed, TimeSpan idleFor)
        {
            if (!keyboardLit)
            {
                return KeyboardIdleAction.None;
            }

            if (!idleOffEnabled)
            {
                return dimmed ? KeyboardIdleAction.Restore : KeyboardIdleAction.None;
            }

            if (!dimmed && idleFor >= Timeout)
            {
                return KeyboardIdleAction.Dim;
            }

            if (dimmed && idleFor < Timeout)
            {
                return KeyboardIdleAction.Restore;
            }

            return KeyboardIdleAction.None;
        }

        internal static void NoteActivity()
        {
            _lastActivityTick = Environment.TickCount;
        }

        internal static TimeSpan ReadIdleDuration()
        {
            var idle = unchecked(Environment.TickCount - _lastActivityTick);
            return idle <= 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(idle);
        }

        internal static bool Register(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            var device = new RawInputDevice
            {
                UsagePage = HidUsagePageGeneric,
                Usage = HidUsageKeyboard,
                Flags = RidEvInputSink,
                Target = hwnd
            };
            return RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(RawInputDevice)));
        }

        internal static void Unregister()
        {
            var device = new RawInputDevice
            {
                UsagePage = HidUsagePageGeneric,
                Usage = HidUsageKeyboard,
                Flags = RidEvRemove,
                Target = IntPtr.Zero
            };
            RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(RawInputDevice)));
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(
            RawInputDevice[] devices,
            uint count,
            uint size);

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            internal ushort UsagePage;
            internal ushort Usage;
            internal int Flags;
            internal IntPtr Target;
        }
    }
}
