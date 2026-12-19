using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AorusControl.Hardware;
using Microsoft.Win32;

[assembly: InternalsVisibleTo("AorusControl.Tests")]

namespace AorusControl
{
    internal enum ProgramMode
    {
        Normal,
        DryRun,
        Diagnose,
        Canary,
        Invalid,
        ImportFanTable
    }

    internal static class Program
    {
        private const int AttachParentProcess = -1;
        private const int ErrorAccessDenied = 5;
        private const int HwndBroadcast = 0xFFFF;
        private const string InstanceMutexName = @"Local\AorusControl";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const bool AutomaticRestoreEnabled = true;

        [System.STAThread]
        internal static void Main(string[] arguments)
        {
            UiLanguage.Load(new SettingsStore().DirectoryPath, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            var mode = ParseArguments(arguments);
            if (mode == ProgramMode.DryRun)
            {
                Environment.ExitCode = Run(
                    arguments,
                    null,
                    null,
                    null,
                    null,
                    null,
                    dryRunStartup: StartDryRun);
                return;
            }

            string consoleError;
            if (mode != ProgramMode.Normal)
            {
                if (!AttachParentConsole(out consoleError))
                {
                    Console.Error.WriteLine("Console attach: " + consoleError);
                }
            }

            Func<int> run = () => Run(
                    arguments,
                    DeviceDiscovery.Collect,
                    () => StartNormal(arguments),
                    Console.WriteLine,
                    WriteLog,
                    RunCanary,
                    DeviceDiscovery.ReadFanTableCandidate);
            if (mode == ProgramMode.Canary || mode == ProgramMode.ImportFanTable)
            {
                try
                {
                    bool ownsMutex;
                    using (var mutex = new Mutex(true, InstanceMutexName, out ownsMutex))
                    {
                        Environment.ExitCode = RunExclusiveWriteCommand(ownsMutex, Console.WriteLine, run);
                        GC.KeepAlive(mutex);
                    }
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine("Exclusive write gate failed: " + exception.GetBaseException().Message);
                    Environment.ExitCode = 3;
                }
                return;
            }

            Environment.ExitCode = run();
        }

        internal static ProgramMode ParseArguments(string[] arguments)
        {
            if (arguments == null || arguments.Length == 0)
            {
                return ProgramMode.Normal;
            }

            if (arguments.Length == 1 && string.Equals(arguments[0], "--dry-run", StringComparison.Ordinal))
            {
                return ProgramMode.DryRun;
            }

            if (arguments.Length == 1 && string.Equals(arguments[0], "--diagnose", StringComparison.Ordinal))
            {
                return ProgramMode.Diagnose;
            }

            if (arguments.Length == 1 && string.Equals(arguments[0], "--autostart", StringComparison.Ordinal))
            {
                return ProgramMode.Normal;
            }

            if (arguments.Length == 2 &&
                string.Equals(arguments[0], "--import-fan-table", StringComparison.Ordinal) &&
                string.Equals(arguments[1], "--acknowledge-settings-write", StringComparison.Ordinal))
            {
                return ProgramMode.ImportFanTable;
            }

            CanaryScenario scenario;
            return CanaryRunner.TryParseArguments(arguments, out scenario) ? ProgramMode.Canary : ProgramMode.Invalid;
        }

        internal static int RunExclusiveWriteCommand(bool ownsMutex, Action<string> writeLine, Func<int> command)
        {
            if (!ownsMutex)
            {
                if (writeLine != null)
                {
                    writeLine("Write command blocked: close the running AORUS Control tray application first.");
                }
                return 3;
            }

            return command == null ? 3 : command();
        }

        internal static int Run(
            string[] arguments,
            Func<DiscoverySnapshot> readOnlyDiscovery,
            Action normalStartup,
            Action<string> writeLine,
            Func<string, string, TimeSpan, int?, string> writeLog,
            Func<CanaryScenario, int> runCanary,
            Func<FanTableSnapshot> readFanTableCandidate = null,
            SettingsStore settingsStore = null,
            Action dryRunStartup = null)
        {
            var mode = ParseArguments(arguments);
            if (mode == ProgramMode.DryRun)
            {
                if (dryRunStartup == null)
                {
                    return 3;
                }

                dryRunStartup();
                return 0;
            }

            if (mode == ProgramMode.Normal)
            {
                normalStartup();
                return 0;
            }

            if (mode == ProgramMode.Invalid)
            {
                writeLine("Usage: AorusControl.exe --dry-run | --diagnose | --import-fan-table --acknowledge-settings-write | --canary <name> --acknowledge-hardware-write");
                return 2;
            }

            if (mode == ProgramMode.ImportFanTable)
            {
                if (readFanTableCandidate == null)
                {
                    writeLine("Fan-table import failed: GCC fan-table reader is unavailable.");
                    return 1;
                }

                try
                {
                    var store = settingsStore ?? new SettingsStore();
                    var import = FanController.ConfirmImport(
                        readFanTableCandidate,
                        candidate =>
                        {
                            writeLine("Fan-table import candidate: 30 bytes, 15 points.");
                            writeLine("Fan-table bytes: " + BitConverter.ToString(candidate.Bytes));
                        },
                        candidate => SaveImportedFanTable(store, candidate));
                    if (!import.Confirmed)
                    {
                        writeLine("Fan-table import failed: " + (import.Error ?? "candidate was not confirmed."));
                        return 1;
                    }

                    writeLine("Fan-table import confirmed and saved to app settings.");
                    return 0;
                }
                catch (Exception exception)
                {
                    writeLine("Fan-table import failed: " + exception.GetBaseException().Message);
                    return 1;
                }
            }

            if (mode == ProgramMode.Canary)
            {
                CanaryScenario scenario;
                if (!CanaryRunner.TryParseArguments(arguments, out scenario))
                {
                    return 2;
                }

                if (runCanary == null)
                {
                    return 3;
                }

                try
                {
                    return runCanary(scenario);
                }
                catch (Exception exception)
                {
                    writeLine("Canary failed: " + exception.GetBaseException().Message);
                    return 1;
                }
            }

            try
            {
                var started = DateTime.UtcNow;
                var snapshot = DeviceDiscovery.Collect(readOnlyDiscovery);
                writeLine(DeviceDiscovery.BuildReport(snapshot));
                var logError = writeLog(
                    "diagnose",
                    DeviceDiscovery.BuildLogDetail(snapshot),
                    DateTime.UtcNow - started,
                    null);
                if (logError != null)
                {
                    writeLine("Diagnostics log unavailable: " + logError);
                }
                return 0;
            }
            catch (Exception exception)
            {
                writeLine("Diagnostics failed: " + exception.GetBaseException().Message);
                return 1;
            }
        }

        private static void StartNormal(string[] arguments)
        {
            var startHidden = arguments != null
                && Array.Exists(arguments, argument => string.Equals(argument, "--autostart", StringComparison.Ordinal));
            bool ownsMutex;
            using (var mutex = new Mutex(true, InstanceMutexName, out ownsMutex))
            {
                var showMessage = RegisterWindowMessage("AorusControl.ShowWindow.v1");
                SingleInstanceDecision.Run(
                    ownsMutex,
                    () => PostMessage(new IntPtr(HwndBroadcast), showMessage, IntPtr.Zero, IntPtr.Zero),
                    () => RunNormalApplication(showMessage, startHidden));
                GC.KeepAlive(mutex);
            }
        }

        private static void StartDryRun()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var settings = AppSettings.CreateDefaults();
            var records = new List<string>();
            var coordinator = CreateCoordinator(settings, saved => { }, null, true, records.Add);
            var form = new MainForm(coordinator, settings, UiCapabilities.ForDryRun(settings), true,
                enabled => Tuple.Create(enabled, (string)null));
            using (var context = new TrayApplicationContext(form, settings, true, null, null, false, null))
            {
                Application.Run(context);
            }
        }

        private static void RunNormalApplication(int showMessage, bool startHidden)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var store = new SettingsStore();
            var loaded = store.Load();
            var settings = loaded.Settings;
            var autostart = Autostart.WindowsActions();
            settings.StartWithWindows = Autostart.IsEnabled(autostart);
            var autostartNotice = settings.StartWithWindows && loaded.HasPersistedSettings
                ? Autostart.Migrate(Application.ExecutablePath, autostart) : null;

            var writer = LightingController.CreateProductionWriter();
            var coordinator = CreateCoordinator(settings, store.Save, writer, false);
            var form = new MainForm(
                coordinator,
                settings,
                UiCapabilities.ForNormal(settings, new DiscoverySnapshot()),
                false,
                enabled => SetOwnAutostart(store, settings, enabled),
                () => store.Save(settings));
            form.ShowMessage = showMessage;

            var notice = BuildStartupNotice(loaded, IsGccAutostartEnabled()) ?? autostartNotice;
            if (notice != null) WriteLog("startup", notice, TimeSpan.Zero, 1);
            using (var context = new TrayApplicationContext(
                form,
                settings,
                false,
                DeviceDiscovery.CollectForControl,
                coordinator.Restore,
                AutomaticRestoreEnabled && loaded.HasPersistedSettings,
                notice,
                startHidden))
            {
                Application.Run(context);
            }
        }

        internal static ControlCoordinator CreateCoordinator(
            AppSettings settings,
            Action<AppSettings> save,
            LightingWriter lightingWriter,
            bool dryRun,
            Action<string> record = null)
        {
            record = record ?? (entry => { });
            OperationResult unavailable(string block)
            {
                return new OperationResult(false, false, block + " is unavailable until its live canary passes.");
            }

            var gigabyteWmi = dryRun ? null : new GigabyteWmi();
            var fanController = dryRun ? null : new FanController(gigabyteWmi.WriteAsync, Thread.Sleep);

            return new ControlCoordinator(settings, LifecyclePolicy.RestoreDeadline, new ControlCoordinator.Dependencies
            {
                ApplyFan = (mode, table) =>
                {
                    if (dryRun)
                    {
                        record("fan:" + mode);
                        return Task.FromResult(new FanApplyResult(true, true, 1, null));
                    }

                    return Task.Run(async () =>
                    {
                        var access = DeviceDiscovery.CheckControlAccess();
                        if (!access.FansWriteAvailable)
                            return new FanApplyResult(false, false, 0, UiLanguage.Pick("Вентиляторы: конфликт программ или недоступен WMI.", "Fans: application conflict or WMI unavailable."));
                        return await fanController.ApplyAsync(mode, table, access.NvThermalAvailable).ConfigureAwait(false);
                    });
                },
                ApplyOverlay = mode =>
                {
                    if (dryRun) record("overlay:" + mode);
                    return Task.FromResult(dryRun ? new OperationResult(true, true, null) : unavailable("Power overlay"));
                },
                ApplyPowerPlan = mode =>
                {
                    if (dryRun)
                    {
                        record("power-plan:" + mode);
                        return Task.FromResult(new OperationResult(true, true, null));
                    }

                    return Task.Run(() => DeviceDiscovery.NoConflict()
                        ? new PowerPlanController().Apply(mode)
                        : new OperationResult(false, false, UiLanguage.Pick("План не изменён: проверьте GCC и OpenRGB.", "Power plan unchanged: check GCC and OpenRGB.")));
                },
                ApplyDynamicBoost = enabled =>
                {
                    if (dryRun)
                    {
                        record("dynamic-boost:" + enabled);
                        return Task.FromResult(new OperationResult(true, true, null));
                    }

                    return Task.Run(async () =>
                    {
                        try
                        {
                            if (!DeviceDiscovery.CheckControlAccess().DynamicBoostWriteAvailable)
                                return new OperationResult(false, false, UiLanguage.Pick("Boost: конфликт программ или недоступен WMI.", "Boost: application conflict or WMI unavailable."));
                            await gigabyteWmi.SetDynamicBoostStatus(enabled).ConfigureAwait(false);
                            return new OperationResult(true, true, null);
                        }
                        catch (Exception exception)
                        {
                            return new OperationResult(false, true, exception.GetBaseException().Message);
                        }
                    });
                },
                ApplyCpu = target =>
                {
                    if (dryRun) record("cpu:" + target);
                    return Task.FromResult(dryRun ? new OperationResult(true, true, null) : unavailable("CPU profile"));
                },
                ApplyCharge = limit =>
                {
                    if (dryRun)
                    {
                        record("charge:" + limit);
                        return Task.FromResult(new OperationResult(true, true, null));
                    }

                    return Task.Run(async () =>
                    {
                        try
                        {
                            var policy = DeviceDiscovery.CheckControlAccess();
                            if (!policy.ChargeWriteAvailable)
                                return new OperationResult(false, false, UiLanguage.Pick("Зарядка: конфликт программ или недоступен WMI.", "Charging: application conflict or WMI unavailable."));
                            await gigabyteWmi.ApplyChargeLimit(limit).ConfigureAwait(false);
                            var actual = policy.ChargeReadBackAvailable
                                ? await gigabyteWmi.GetChargePolicy().ConfigureAwait(false) : ChargePolicyState.Unknown;
                            return VerifyCharge(limit, actual);
                        }
                        catch (Exception exception)
                        {
                            return new OperationResult(false, true, exception.GetBaseException().Message);
                        }
                    });
                },
                ApplyLighting = (zone, enabled, brightness) =>
                {
                    if (dryRun)
                    {
                        record("lighting:" + zone + ":" + enabled + ":" + brightness);
                        return Task.FromResult(new OperationResult(true, true, null));
                    }
                    return ApplyLighting(lightingWriter, zone, enabled, brightness);
                },
                Discover = () => dryRun
                    ? Task.FromResult(true)
                    : Task.Run(() =>
                    {
                        var snapshot = DeviceDiscovery.CollectForControl();
                        return DeviceDiscovery.EvaluatePolicy(snapshot).AnyVendorWriteAvailable;
                    }),
                Deadline = timeout => Task.Delay(timeout),
                SaveSettings = save,
                PowerSource = dryRun ? (Func<PowerLineStatus>)null : (() => SystemInformation.PowerStatus.PowerLineStatus),
                StartThrottleStop = dryRun ? (Func<string, Func<bool>, Task<OperationResult>>)null
                    : ((path, current) => Task.Run(() =>
                    {
                        if (!current() || !DeviceDiscovery.NoConflict())
                            return new OperationResult(false, false, UiLanguage.Pick("Запуск ThrottleStop отменён.", "ThrottleStop launch cancelled."));
                        var message = ThrottleStopLaunch.TryStart(true, path, ThrottleStopLaunch.IsRunning,
                            file => ThrottleStopLaunch.Start(file, current));
                        return new OperationResult(message == null, false, message);
                    })),
                SwitchThrottleStop = dryRun ? (Func<string, int, Func<bool>, Task<OperationResult>>)null : ThrottleStopProfiles.Apply,
                Log = dryRun ? (Action<string, string, bool>)null : ((key, detail, ok) =>
                    WriteLog(key, detail, TimeSpan.Zero, ok ? (int?)null : 1)),
                ReadTelemetry = dryRun ? (Func<TelemetryReading>)null : (() => TelemetryDisplay.Read(gigabyteWmi))
            });
        }

        internal static OperationResult VerifyCharge(ChargeLimit desired, ChargePolicyState actual)
        {
            if (actual == ChargePolicyState.Unknown)
                return new OperationResult(true, true, UiLanguage.Pick("Команда зарядки отправлена; ответ устройства недоступен.", "Charge command sent; no device response available."));
            if ((actual == ChargePolicyState.Full) != (desired == ChargeLimit.Full))
                return new OperationResult(false, true, UiLanguage.Pick("Устройство не подтвердило режим зарядки.", "Charge mode not confirmed by device."));
            return new OperationResult(true, true, actual == ChargePolicyState.Limited
                ? UiLanguage.Pick("Ограничение включено. Точный порог не читается.", "Limit enabled. Exact threshold unavailable.") : null);
        }

        private static Task<OperationResult> ApplyLighting(LightingWriter writer, LightingZone zone, bool enabled, int brightness)
        {
            return Task.Run(() =>
            {
                var started = DateTime.UtcNow;
                if (writer == null)
                {
                    return new OperationResult(false, false, "Lighting writer is unavailable.");
                }

                var snapshot = DeviceDiscovery.CollectForControl();
                var policy = DeviceDiscovery.EvaluatePolicy(snapshot);
                var available = zone == LightingZone.Keyboard ? policy.KeyboardWriteAvailable : policy.RearWriteAvailable;
                if (!available)
                {
                    return new OperationResult(false, false, "Fresh lighting discovery rejected the write.");
                }

                var result = enabled ? writer.SetStaticWhite(zone, brightness) : writer.SetOff(zone);
                var fingerprint = zone == LightingZone.Keyboard
                    ? LightingController.KeyboardFingerprint
                    : LightingController.RearFingerprint;
                WriteLog(
                    "lighting-ui",
                    "zone=" + zone + "; vid=" + fingerprint.VendorId.ToString("X4") +
                    "; pid=" + fingerprint.ProductId.ToString("X4") + "; reportId=00; reportLength=9; status=" +
                    result.Status + "; attempts=" + result.Attempts,
                    DateTime.UtcNow - started,
                    result.ErrorCode);
                if (result.Status == LightingWriteStatus.InFlight)
                {
                    writer.WaitForIdle(Timeout.InfiniteTimeSpan);
                    return new OperationResult(false, true, "Lighting call exceeded its deadline; retry explicitly.");
                }
                if (result.Status == LightingWriteStatus.Confirmed)
                {
                    return new OperationResult(true, true, null);
                }
                return new OperationResult(false, result.Status == LightingWriteStatus.Unknown,
                    result.Status == LightingWriteStatus.Rejected ? "Lighting write was rejected before native I/O." : "Lighting state is unknown.");
            });
        }

        private static Tuple<bool, string> SetOwnAutostart(SettingsStore store, AppSettings settings, bool enabled)
        {
            var actions = Autostart.WindowsActions();
            try
            {
                Autostart.Apply(enabled, Application.ExecutablePath, actions);
            }
            catch (Exception exception)
            {
                var actual = Autostart.IsEnabled(actions);
                settings.StartWithWindows = actual;
                return Tuple.Create(actual, UiLanguage.Pick("Автозапуск не изменён: ", "Startup setting unchanged: ") + exception.GetBaseException().Message);
            }

            var registered = actions.TaskExists();
            var leftover = Autostart.IsEnabled(actions);
            if (enabled ? !registered : leftover)
            {
                settings.StartWithWindows = leftover;
                return Tuple.Create(leftover,
                    UiLanguage.Pick("Автозапуск не изменён: ", "Startup setting unchanged: ") + (Autostart.LastError ?? UiLanguage.Pick("задача планировщика недоступна.", "Task Scheduler unavailable.")));
            }

            var actualEnabled = registered;

            try
            {
                settings.StartWithWindows = actualEnabled;
                store.Save(settings);
                return Tuple.Create(actualEnabled, (string)null);
            }
            catch (Exception exception)
            {
                settings.StartWithWindows = actualEnabled;
                return Tuple.Create(actualEnabled,
                    UiLanguage.Pick("Запись автозапуска изменена, но settings.xml не сохранён: ", "Logon task changed but settings.xml could not be saved: ") + exception.GetBaseException().Message);
            }
        }

        private static bool IsGccAutostartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    foreach (var name in key.GetValueNames())
                    {
                        if (IsGccRunEntry(name, key.GetValue(name) as string)) return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        internal static bool IsGccRunEntry(string name, string command)
        {
            if (string.Equals(name, "GCC", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrWhiteSpace(command)) return false;
            var text = Environment.ExpandEnvironmentVariables(command.Trim());
            string executable;
            if (text.StartsWith("\"", StringComparison.Ordinal))
            {
                var closing = text.IndexOf('\"', 1);
                executable = closing > 1 ? text.Substring(1, closing - 1) : text.Trim('\"');
            }
            else
            {
                var space = text.IndexOf(' ');
                executable = space > 0 ? text.Substring(0, space) : text;
            }
            return string.Equals(Path.GetFileName(executable), "GCC.exe", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildStartupNotice(SettingsLoadResult loaded, bool gccAutostart)
        {
            if (!loaded.HasPersistedSettings && loaded.CurrentError == null)
                return UiLanguage.Pick("Нет сохранённых настроек. Для автоприменения сохраните выбор в «Питание и ThrottleStop».", "No saved settings. Save a selection in Power and ThrottleStop to enable automatic application.");
            if (gccAutostart)
            {
                return UiLanguage.Pick("Автозапуск GCC включён. Отключите его вручную, чтобы программы не конфликтовали.", "GCC starts automatically. Disable its startup manually to prevent conflicts.");
            }
            if (loaded.CurrentError != null)
            {
                return loaded.UsedPrevious
                    ? UiLanguage.Pick("settings.xml повреждён; загружена предыдущая копия.", "Damaged settings.xml; loaded the previous copy.")
                    : UiLanguage.Pick("Настройки повреждены. Для автоприменения сохраните выбор в «Питание и ThrottleStop».", "Damaged settings. Save a selection in Power and ThrottleStop to enable automatic application.");
            }
            return null;
        }

        private static int RunCanary(CanaryScenario scenario)
        {
            var gigabyteWmi = new GigabyteWmi();
            var fanController = new FanController(gigabyteWmi.WriteAsync, System.Threading.Thread.Sleep);
            var powerOverlay = new PowerOverlay();
            return CanaryRunner.Run(
                scenario,
                new CanaryRunner.Dependencies
                {
                    Discover = DeviceDiscovery.Collect,
                    Writer = LightingController.CreateProductionWriter((zone, command, length, result) =>
                    {
                        var fingerprint = zone == LightingZone.Keyboard
                            ? LightingController.KeyboardFingerprint
                            : LightingController.RearFingerprint;
                        WriteLog(
                            "lighting-late",
                            "zone=" + zone + "; vid=" + fingerprint.VendorId.ToString("X4") + "; pid=" + fingerprint.ProductId.ToString("X4") +
                            "; reportId=00; command=" + command.ToString("X2") + "; reportLength=" + length +
                            "; status=" + (result == null ? "unknown" : (result.Succeeded ? "confirmed" : "failed")) +
                            "; error=" + (result == null || !result.ErrorCode.HasValue ? "none" : result.ErrorCode.Value.ToString()),
                            TimeSpan.Zero,
                            result == null ? (int?)null : result.ErrorCode);
                    }),
                    FanController = fanController,
                    ReadFanTable = () => new SettingsStore().Load().Settings.FanTable,
                    DisplayFanTable = candidate => Console.WriteLine("Persisted Dynamic fan table: " + BitConverter.ToString(candidate.Bytes)),
                    HasConfirmedSafeFanState = () => false,
                    ApplyOverlay = overlayMode => TryHardware(() => powerOverlay.Apply(overlayMode)),
                    ConfirmOverlay = overlayMode => TryHardware(() => powerOverlay.Confirm(overlayMode)),
                    ApplyDynamicBoost = enabled => TryHardware(() => gigabyteWmi.SetDynamicBoostStatus(enabled).GetAwaiter().GetResult()),
                    ApplyCharge = limit => TryHardware(() => gigabyteWmi.ApplyChargeLimit(limit).GetAwaiter().GetResult()),
                    ReadChargePolicy = () => gigabyteWmi.GetChargePolicy().GetAwaiter().GetResult(),
                    ApplyCpu = target => CpuProfileController.ApplyInstalled(target, TimeSpan.FromSeconds(5)),
                    WriteLog = WriteLog,
                    Output = Console.WriteLine
                });
        }

        private static void SaveImportedFanTable(SettingsStore store, FanTableSnapshot candidate)
        {
            if (store == null)
            {
                throw new ArgumentNullException("store");
            }

            if (candidate == null)
            {
                throw new ArgumentNullException("candidate");
            }

            var settings = store.Load().Settings;
            if (settings == null)
            {
                throw new InvalidOperationException("App settings are unavailable.");
            }

            FanProfiles.MigrateLegacy(settings);
            FanProfiles.UpsertImported(settings, candidate.Bytes);
            store.Save(settings);
        }

        private static string WriteLog(string operation, string detail, TimeSpan duration, int? errorCode)
        {
            string error;
            return new AppLog().TryWrite(operation, detail, duration, errorCode, out error) ? null : error;
        }

        private static bool TryHardware(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool AttachParentConsole(out string error)
        {
            error = null;
            if (!AttachConsole(AttachParentProcess) && Marshal.GetLastWin32Error() != ErrorAccessDenied)
            {
                error = "Win32 error " + Marshal.GetLastWin32Error() + ".";
                return false;
            }

            try
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
                Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }

            return true;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegisterWindowMessage(string value);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
