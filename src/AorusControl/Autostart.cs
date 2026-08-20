using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AorusControl
{
    internal static class Autostart
    {
        internal const string TaskName = "AorusControl";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "AorusControl";

        internal sealed class Actions
        {
            internal Func<bool> RunExists;
            internal Func<bool> TaskExists;
            internal Func<string, bool> CreateTask;
            internal Action DeleteTask;
            internal Action DeleteRun;
        }

        internal static string LastError;

        internal static string BuildCreateArguments(string executablePath)
        {
            return "/Create /F /TN \"" + TaskName + "\" /SC ONLOGON /RL HIGHEST /TR \"\\\"" + executablePath + "\\\" --autostart\"";
        }

        internal static string BuildQueryArguments()
        {
            return "/Query /TN \"" + TaskName + "\"";
        }

        internal static string BuildDeleteArguments()
        {
            return "/Delete /F /TN \"" + TaskName + "\"";
        }

        internal static bool IsEnabled(Actions actions)
        {
            return actions.TaskExists() || actions.RunExists();
        }

        internal static bool Apply(bool enabled, string executablePath, Actions actions)
        {
            if (enabled)
            {
                if (!actions.CreateTask(executablePath))
                {
                    return false;
                }

                actions.DeleteRun();
                return true;
            }

            actions.DeleteTask();
            actions.DeleteRun();
            return false;
        }

        internal static Actions WindowsActions()
        {
            return new Actions
            {
                RunExists = RunValueExists,
                TaskExists = TaskExists,
                CreateTask = CreateLogonTask,
                DeleteTask = DeleteLogonTask,
                DeleteRun = DeleteRunValue
            };
        }

        internal static bool RunValueExists()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    return key != null && key.GetValue(RunValueName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        internal static bool TaskExists()
        {
            string error;
            return RunSchtasks(BuildQueryArguments(), out error);
        }

        internal static bool CreateLogonTask(string executablePath)
        {
            string error;
            if (RunSchtasks(BuildCreateArguments(executablePath), out error))
            {
                LastError = null;
                return true;
            }

            LastError = error;
            return false;
        }

        internal static void DeleteLogonTask()
        {
            string error;
            if (!RunSchtasks(BuildDeleteArguments(), out error) && TaskExists())
            {
                LastError = error;
            }
        }

        internal static void DeleteRunValue()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception exception)
            {
                LastError = exception.GetBaseException().Message;
            }
        }

        private static bool RunSchtasks(string arguments, out string error)
        {
            error = null;
            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var process = Process.Start(info))
                {
                    if (process == null)
                    {
                        error = "schtasks не запущен.";
                        return false;
                    }

                    var output = process.StandardOutput.ReadToEnd();
                    var stderr = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(15000))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }

                        error = "schtasks не ответил.";
                        return false;
                    }

                    if (process.ExitCode != 0)
                    {
                        error = FirstNonEmpty(stderr, output, "код " + process.ExitCode);
                        return false;
                    }

                    return true;
                }
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        private static string FirstNonEmpty(string first, string second, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first.Trim();
            }

            if (!string.IsNullOrWhiteSpace(second))
            {
                return second.Trim();
            }

            return fallback;
        }
    }
}
