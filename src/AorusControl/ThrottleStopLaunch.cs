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
                return "ThrottleStop не указан.";
            }

            if (!IsUsablePath(path))
            {
                return "ThrottleStop не найден.";
            }

            try
            {
                start(path);
                return null;
            }
            catch (Exception exception)
            {
                return "ThrottleStop не запущен: " + exception.GetBaseException().Message;
            }
        }

        internal static bool IsUsablePath(string path)
        {
            return !string.IsNullOrWhiteSpace(path)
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
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized
            };
        }

        internal static void Start(string path)
        {
            var process = Process.Start(CreateStartInfo(path));
            if (process != null)
            {
                process.Dispose();
            }
        }
    }
}
