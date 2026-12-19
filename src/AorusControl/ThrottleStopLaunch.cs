using System;
using System.Diagnostics;
using System.IO;

namespace AorusControl
{
    internal static class ThrottleStopLaunch
    {
        internal const string FileName = "ThrottleStop.exe";

        internal static bool ShouldStart(bool enabled, string path, bool alreadyRunning)
        {
            return enabled && !alreadyRunning && IsUsablePath(path);
        }

        internal static string TryStart(bool enabled, string path, Func<bool> isRunning, Action<string> start)
        {
            if (!enabled)
            {
                return null;
            }

            if (isRunning != null && isRunning())
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                return UiLanguage.Pick("ThrottleStop не указан.", "ThrottleStop not configured.");
            }

            if (!IsUsablePath(path))
            {
                return UiLanguage.Pick("ThrottleStop не найден.", "ThrottleStop not found.");
            }

            try
            {
                start(path);
                return null;
            }
            catch (Exception exception)
            {
                return UiLanguage.Pick("ThrottleStop не запущен: ", "ThrottleStop could not start: ") + exception.GetBaseException().Message;
            }
        }

        internal static bool IsUsablePath(string path)
        {
            return ThrottleStopProfiles.LocalPath(path)
                && string.Equals(Path.GetFileName(path), FileName, StringComparison.OrdinalIgnoreCase)
                && File.Exists(path);
        }

        internal static bool IsRunning()
        {
            var processes = Process.GetProcessesByName("ThrottleStop");
            try
            {
                return processes.Length > 0;
            }
            finally
            {
                for (var index = 0; index < processes.Length; index++)
                {
                    processes[index].Dispose();
                }
            }
        }

        internal static ProcessStartInfo CreateStartInfo(string path)
        {
            return new ProcessStartInfo
            {
                FileName = path,
                WorkingDirectory = Path.GetDirectoryName(path),
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Minimized
            };
        }

        internal static void Start(string path, Func<bool> current)
        {
            using (ThrottleStopProfiles.OpenVerified(path))
            {
                if (!current()) throw new InvalidOperationException(UiLanguage.Pick("Питание изменилось.", "Power source changed."));
                using (var process = Process.Start(CreateStartInfo(path)))
                {
                    if (process == null) throw new InvalidOperationException(UiLanguage.Pick("Процесс не создан.", "Process not created."));
                }
            }
        }
    }
}
