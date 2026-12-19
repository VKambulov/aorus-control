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

        internal static string BuildTaskXml(string executablePath, string userSid)
        {
            var task = new System.Xml.XmlDocument();
            task.LoadXml(@"<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers><LogonTrigger /></Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId />
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
  <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
  </Settings>
  <Actions Context=""Author"">
    <Exec><Command /><Arguments>--autostart</Arguments></Exec>
  </Actions>
</Task>");
            task.GetElementsByTagName("UserId")[0].InnerText = userSid;
            task.GetElementsByTagName("Command")[0].InnerText = executablePath;
            return task.OuterXml;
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

        internal static bool IsCurrentTask(string xml, string path, string sid)
        {
            return MatchesTask(xml, path, sid, true);
        }

        internal static bool MatchesTask(string xml, string path, string sid, bool requireUpdated)
        {
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            doc.LoadXml(xml);
            var ns = new System.Xml.XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
            string value(string xpath) => doc.SelectSingleNode("/t:Task/" + xpath, ns)?.InnerText;
            var triggerUser = value("t:Triggers/t:LogonTrigger/t:UserId");
            return doc.SelectNodes("/t:Task/t:Actions/*", ns).Count == 1
                && doc.SelectNodes("/t:Task/t:Triggers/*", ns).Count == 1
                && doc.SelectNodes("/t:Task/t:Principals/*", ns).Count == 1
                && doc.SelectSingleNode("/t:Task/t:Triggers/t:LogonTrigger", ns) != null
                && (string.IsNullOrEmpty(triggerUser) || triggerUser == sid)
                && string.Equals(value("t:Actions/t:Exec/t:Command"), path, StringComparison.OrdinalIgnoreCase)
                && value("t:Actions/t:Exec/t:Arguments") == "--autostart"
                && value("t:Principals/t:Principal/t:UserId") == sid
                && value("t:Principals/t:Principal/t:RunLevel") == "HighestAvailable"
                && value("t:Principals/t:Principal/t:LogonType") == "InteractiveToken"
                && (!requireUpdated ||
                    (value("t:Settings/t:ExecutionTimeLimit") == "PT0S" &&
                     value("t:Settings/t:DisallowStartIfOnBatteries") == "false" &&
                     value("t:Settings/t:StopIfGoingOnBatteries") == "false"));
        }

        // Migrate our own task without ever saving the entire settings document at logon.
        internal static string Migrate(string path, Actions actions)
        {
            try
            {
                if (actions.TaskExists())
                {
                    using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                    {
                        var sid = identity.User.Value;
                        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                        scheduler.Connect();
                        dynamic task = scheduler.GetFolder(@"\").GetTask(TaskName);
                        if (!(bool)task.Enabled) return UiLanguage.Pick("Задача входа отключена в планировщике.", "The logon task is disabled in Task Scheduler.");
                        var xml = (string)task.Xml;
                        if (IsCurrentTask(xml, path, sid)) return null;
                        if (!MatchesTask(xml, path, sid, false))
                            return UiLanguage.Pick("Задача входа отличается от штатной. Она не изменена.", "The logon task has a custom configuration. It was not changed.");
                        dynamic def = task.Definition;
                        def.Settings.ExecutionTimeLimit = "PT0S";
                        def.Settings.DisallowStartIfOnBatteries = false;
                        def.Settings.StopIfGoingOnBatteries = false;
                        scheduler.GetFolder(@"\").RegisterTaskDefinition(TaskName, def, 4, sid, null, 3, Type.Missing);
                        return null;
                    }
                }
                if (!actions.RunExists()) return null;
                return Apply(true, path, actions) ? null : UiLanguage.Pick("Не удалось перенести автозапуск.", "Could not migrate the logon task.");
            }
            catch (Exception ex)
            {
                return UiLanguage.Pick("Автозапуск: ", "Start with Windows: ") + ex.GetBaseException().Message;
            }
        }

        internal static bool TaskExists()
        {
            string error;
            return RunSchtasks(BuildQueryArguments(), out error);
        }

        internal static bool CreateLogonTask(string executablePath)
        {
            const int createOrUpdate = 6;
            const int interactiveToken = 3;
            try
            {
                using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                {
                    var sid = identity.User.Value;
                    dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                    scheduler.Connect();
                    scheduler.GetFolder(@"\").RegisterTask(TaskName, BuildTaskXml(executablePath, sid),
                        createOrUpdate, sid, null, interactiveToken, Type.Missing);
                }

                LastError = null;
                return true;
            }
            catch (Exception exception)
            {
                LastError = exception.GetBaseException().Message;
                return false;
            }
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
                        error = UiLanguage.Pick("schtasks не запущен.", "Could not start schtasks.");
                        return false;
                    }

                    var output = ProcessOutput.Read(process, 15000, out var stderr);
                    if (output == null)
                    {
                        error = UiLanguage.Pick("schtasks не ответил.", "schtasks did not respond.");
                        return false;
                    }

                    if (process.ExitCode != 0)
                    {
                        error = FirstNonEmpty(stderr, output, UiLanguage.Pick("код ", "code ") + process.ExitCode);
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
