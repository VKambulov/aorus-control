using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using AorusControl.Hardware;

namespace AorusControl.Tests
{
    internal static class ReliabilityTests
    {
        private static void CorruptSettingsArePreserved()
        {
            var folder = Path.Combine(Path.GetTempPath(), "aorus-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new SettingsStore(folder);
                var wrong = Path.Combine(folder, "ThrottleStop.exe");
                File.WriteAllText(wrong, "not a trusted executable");
                TestAssert.Throws<InvalidOperationException>(() => { using (ThrottleStopProfiles.OpenVerified(wrong)) { } });
                TestAssert.True(!store.Load().HasPersistedSettings, "Empty directory is not a preset.");
                var settings = AppSettings.CreateDefaults();
                settings.ChargeLimit = ChargeLimit.Balanced;
                TestAssert.True(settings.ResumeEnabled, "Legacy sleep behavior.");
                store.Save(settings);
                var profiles = PowerProfiles.FromCurrent(settings);
                profiles.Separate = true;
                profiles.Ac.ThrottleStop = 2;
                profiles.Battery.ThrottleStop = 4;
                profiles.Battery.Plan = "PowerSaver";
                profiles.Battery.Fan = "Quiet";
                profiles.Battery.Keyboard = 10;
                settings.Profiles = profiles;
                settings.RestoreAfterSleep = false;
                store.Save(settings);
                settings = store.Load().Settings;
                TestAssert.True(!settings.ResumeEnabled, "Explicit opt-out must survive round trip.");
                TestAssert.Equal(2, settings.Profiles.Slot(PowerLineStatus.Online));
                TestAssert.Equal(4, settings.Profiles.Slot(PowerLineStatus.Offline));
                TestAssert.Equal(0, settings.Profiles.Slot(PowerLineStatus.Unknown));
                settings.Profiles.Battery.ApplyTo(settings);
                TestAssert.Equal(FanMode.Quiet, settings.FanMode);
                TestAssert.Equal(PowerPlanMode.PowerSaver, settings.PowerPlan.Value);
                TestAssert.Equal(10, settings.KeyboardBrightness);
                TestAssert.Equal(ChargeLimit.Balanced, settings.ChargeLimit);
                settings.Profiles.Ac.ThrottleStop = 5;
                TestAssert.Throws<FormatException>(() => store.Save(settings));
                settings.Profiles.Ac.ThrottleStop = 2;
                store.Save(settings);
                var previous = File.ReadAllText(store.PreviousPath);
                File.WriteAllText(store.CurrentPath, "broken");
                var loaded = store.Load();
                TestAssert.True(loaded.UsedPrevious && loaded.HasPersistedSettings, "Use previous.");
                store.Save(loaded.Settings);
                TestAssert.Equal(previous, File.ReadAllText(store.PreviousPath));
                TestAssert.Equal("broken", File.ReadAllText(Directory.GetFiles(folder, "*.corrupt-*")[0]));
                TestAssert.Equal(ChargeLimit.Balanced, store.Load().Settings.ChargeLimit);
            }
            finally
            {
                for (int retry = 0; Directory.Exists(folder); retry++)
                {
                    try { Directory.Delete(folder, true); }
                    catch (IOException) when (retry < 4) { System.Threading.Thread.Sleep(50); }
                }
            }
        }

        private static void DialogRoundTrip()
        {
            var settings = AppSettings.CreateDefaults();
            settings.Profiles = PowerProfiles.FromCurrent(settings);
            settings.Profiles.Separate = true;
            settings.Profiles.Battery.ThrottleStop = 3;
            settings.Profiles.Ac.ThrottleStop = 1;
            settings.Profiles.Battery.Keyboard = 0;
            settings.Profiles.Battery.Plan = null;
            settings.Profiles.Ac.Plan = "HighPerformance";
            using (var form = new PowerProfilesForm(settings, new[] { "off", "a", "b", "c", "d" }, true))
            {
                var selected = form.ReadSelection();
                TestAssert.Equal(3, selected.Battery.ThrottleStop);
                TestAssert.Equal(1, selected.Ac.ThrottleStop);
                TestAssert.Equal(0, selected.Battery.Keyboard.Value);
                TestAssert.Equal(null, selected.Battery.Plan);
                TestAssert.Equal("HighPerformance", selected.Ac.Plan);
                TestAssert.True(selected.Separate, "AC and DC must remain separate.");
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;
                form.Left = -30000;
                form.Show();
                Application.DoEvents();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var grid = (TableLayoutPanel)typeof(PowerProfilesForm).GetField("_grid", flags).GetValue(form);
                var common = (ComboBox)grid.GetControlFromPosition(1, 1);
                var battery = (ComboBox)grid.GetControlFromPosition(2, 3);
                var separate = (CheckBox)grid.GetControlFromPosition(0, 0);
                TestAssert.True(!common.Enabled && battery.Enabled, "AC/DC edit state.");
                separate.Checked = false;
                TestAssert.True(common.Enabled && !battery.Enabled, "Shared edit state.");
                common.SelectedIndex = 2;
                TestAssert.Equal(2, form.ReadSelection().Slot(PowerLineStatus.Offline));
                separate.Checked = true;
                battery.SelectedIndex = 4;
                foreach (Control c in form.Controls)
                    if (c is FlowLayoutPanel)
                        foreach (Control child in c.Controls)
                            if (child.Text == "Проверить выбор") ((Button)child).PerformClick();
                TestAssert.True(form.ApplyNow && form.Selection.Battery.ThrottleStop == 4, "Submit button returns the new choice.");
                TestAssert.Equal(3, settings.Profiles.Battery.ThrottleStop);
            }
            using (var form = new PowerProfilesForm(AppSettings.CreateDefaults(), new[] { "off", "a", "b", "c", "d" }, false))
            {
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;
                form.Left = -30000;
                form.Show();
                Application.DoEvents();
                foreach (Control c in form.Controls)
                    if (c is FlowLayoutPanel)
                        foreach (Control child in c.Controls)
                            if (child.Text == "Сохранить") ((Button)child).PerformClick();
                TestAssert.True(!form.ApplyNow && form.Selection != null, "Save-only must not apply anything.");
            }
        }

        private static void TestLanguage()
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                TestAssert.True(UiLanguage.Resolve("auto", "en"), "English Windows");
                TestAssert.True(!UiLanguage.Resolve("auto", "ru"), "Russian Windows");
                UiLanguage.Save(dir, "en");
                UiLanguage.Load(dir, "ru");
                TestAssert.Equal("Exit", TrayApplicationContext.ExitLabel);
                var settings = AppSettings.CreateDefaults();
                var coordinator = AorusControl.Program.CreateCoordinator(settings, _ => { }, null, true, _ => { });
                using (var main = new MainForm(coordinator, settings, UiCapabilities.ForDryRun(settings),
                    true, enabled => Tuple.Create(false, (string)null)))
                {
                    main.StartPosition = FormStartPosition.Manual;
                    main.Left = -30000;
                    main.ShowInTaskbar = false;
                    main.Height = 600;
                    main.Show();
                    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    var field = typeof(MainForm).GetField("cardsLayout", flags);
                    var cards = (TableLayoutPanel)field.GetValue(main);
                    var viewport = (ScrollableControl)cards.Parent;
                    var timer = (Control)typeof(MainForm).GetField("keyboardIdleButtons", flags).GetValue(main);
                    viewport.ScrollControlIntoView(timer);
                    Application.DoEvents();
                    var area = viewport.RectangleToClient(timer.RectangleToScreen(timer.ClientRectangle));
                    TestAssert.True(viewport.ClientRectangle.Contains(area) && timer.Bottom <= timer.Parent.Height,
                        "Bottom controls must remain reachable on short screens.");
                    var menu = (ContextMenuStrip)typeof(MainForm).GetField("settingsMenu", flags).GetValue(main);
                    TestAssert.Equal("Power and ThrottleStop…", menu.Items[0].Text);
                    TestAssert.True(!menu.Items[menu.Items.Count - 1].Enabled, "Language must not save in dry run.");
                    main.Hide();
                }
                using (var ui = new PowerProfilesForm(AppSettings.CreateDefaults(),
                    new[] { "Keep", "1", "2", "3", "4" }, true))
                    TestAssert.Equal("Power and ThrottleStop", ui.Text);
                UiLanguage.Save(dir, "ru");
                UiLanguage.Load(dir, "en");
                TestAssert.Equal("Выход", TrayApplicationContext.ExitLabel);
                TestAssert.True(!File.Exists(Path.Combine(dir, "settings.xml")), "Language must not write profiles");
            }
            finally
            {
                UiLanguage.UseEnglish = false;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        private static void TestPowerEvents()
        {
            var s = AppSettings.CreateDefaults();
            s.Profiles = PowerProfiles.FromCurrent(s);
            s.Profiles.Separate = true;
            s.Profiles.Ac.ThrottleStop = 2;
            s.Profiles.Ac.Boost = true;
            s.Profiles.Ac.Plan = "UltimatePerformance";
            s.Profiles.Battery.Fan = "Quiet";
            s.Profiles.Battery.ThrottleStop = 4;
            s.Profiles.Battery.Plan = "PowerSaver";
            var source = PowerLineStatus.Online;
            var calls = new List<string>();
            var log = new List<string>();
            bool cooling = true;
            Task<OperationResult> ok(string what)
            {
                calls.Add(what);
                return Task.FromResult(new OperationResult(true, true, null));
            }
            var deps = new ControlCoordinator.Dependencies
            {
                ApplyFan = (mode, table) =>
                {
                    calls.Add("fan:" + mode);
                    return Task.FromResult(new FanApplyResult(cooling, true, 1, cooling ? null : "failed"));
                },
                ApplyPowerPlan = p => ok("plan:" + p),
                ApplyOverlay = p => ok("overlay"),
                ApplyCpu = p => ok("cpu"),
                ApplyDynamicBoost = enabled => ok("boost:" + enabled),
                ApplyLighting = (zone, enable, level) => ok(zone.ToString()),
                ApplyCharge = charge => ok("charge"),
                Discover = () => Task.FromResult(true),
                SaveSettings = settings => { throw new Exception("Restore must not save."); },
                Deadline = duration => Task.Delay(duration),
                PowerSource = () => source,
                Log = (key, note, success) => log.Add(key + ":" + success),
                SwitchThrottleStop = (path, n, current) => ok("ts:" + n)
            };
            int starts = 0;
            s.LaunchThrottleStopOnStart = true;
            deps.StartThrottleStop = (file, current) =>
            {
                starts++;
                return Task.FromResult(new OperationResult(true, false, null));
            };
            int reads = 0;
            deps.ReadTelemetry = () => { System.Threading.Interlocked.Increment(ref reads); return new TelemetryReading(); };
            var isolated = AppSettings.CreateDefaults();
            string diagnostic = null;
            var simulated = new ControlCoordinator.Dependencies
            {
                ApplyPowerPlan = deps.ApplyPowerPlan,
                ApplyOverlay = deps.ApplyOverlay,
                ApplyCpu = deps.ApplyCpu,
                ApplyDynamicBoost = deps.ApplyDynamicBoost,
                ApplyLighting = deps.ApplyLighting,
                ApplyCharge = deps.ApplyCharge,
                Discover = deps.Discover,
                ApplyFan = (mode, table) => Task.FromResult(mode == FanMode.Turbo
                    ? new FanApplyResult(false, true, 1, "fan failed")
                    : new FanApplyResult(true, true, 3, mode == FanMode.Gaming ? null : "Общий сбой.")),
                SaveSettings = value => { },
                Deadline = duration => Task.Delay(duration),
                Log = (key, detail, success) => diagnostic = detail
            };
            var probe = new ControlCoordinator(isolated, TimeSpan.FromSeconds(20), simulated);
            using (var ui = new MainForm(probe, isolated, UiCapabilities.ForNormal(isolated, new DiscoverySnapshot()),
                true, enabled => Tuple.Create(false, (string)null)))
            {
                var label = (Label)typeof(MainForm).GetField("overallStatus",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(ui);
                var curve = new byte[30];
                for (int point = 0; point < 15; point++)
                {
                    curve[2 * point] = (byte)(30 + 4 * point);
                    curve[2 * point + 1] = (byte)(55 + 10 * point);
                }
                isolated.FanTableBytes = curve;
                isolated.FanMode = FanMode.DynamicCustom;
                var controller = new AorusControl.Hardware.FanController((method, args) =>
                {
                    if (method == "SetNvThermalTarget") throw new InvalidOperationException("Общий сбой.");
                    return Task.FromResult(0);
                }, duration => { });
                var manual = simulated.ApplyFan;
                simulated.ApplyFan = (mode, table) => controller.ApplyAsync(mode, table);
                TestAssert.True(probe.Restore().Result, "Restore custom curve despite NVIDIA failure.");
                TestAssert.Equal(FanMode.DynamicCustom, probe.Fan.Confirmed);
                ui.SetOverallStatus(probe.RestoreNote, false);
                TestAssert.Equal(MainForm.ThemeMuted, label.ForeColor);
                TestAssert.True(!label.Text.Contains("сбой") && diagnostic.Contains("SetNvThermalTarget(0)"), "Log only.");
                simulated.ApplyFan = manual;
                calls.Clear();
                TestAssert.True(probe.SetFanMode(FanMode.Normal).Result, "Fan success");
                ui.SetOverallStatus("OK", false);
                TestAssert.Equal("OK", label.Text);
                TestAssert.Equal(MainForm.ThemeMuted, label.ForeColor);
                TestAssert.True(diagnostic.Contains("SetNvThermalTarget(0)") && diagnostic.Contains("Общий сбой."), "Keep diagnostic.");
                TestAssert.True(probe.SetFanMode(FanMode.Quiet).Result, "Quiet success");
                ui.SetOverallStatus("OK", false);
                TestAssert.True(label.Text.Contains("NVIDIA") && diagnostic.Contains("SetNvThermalTarget(1)"), "Quiet warning");
                TestAssert.Equal(MainForm.ThemeAccent, label.ForeColor);
                ui.SetOverallStatus("other error", true);
                TestAssert.Equal("other error", label.Text);
                TestAssert.Equal(MainForm.ThemeDanger, label.ForeColor);
                TestAssert.True(probe.SetFanMode(FanMode.Gaming).Result, "Clear");
                ui.SetOverallStatus("OK", false);
                TestAssert.True(probe.NvThermalNote == null && label.Text == "OK", "Clear stale warning");
                TestAssert.True(!probe.SetFanMode(FanMode.Turbo).Result, "Fan failure");
                ui.SetOverallStatus("OK", false);
                TestAssert.Equal(MainForm.ThemeDanger, label.ForeColor);
                TestAssert.True(label.Text.Contains("fan failed"), "Real error");
            }
            var c = new ControlCoordinator(s, TimeSpan.FromSeconds(20), deps);
            using (var form = new MainForm(c, s, UiCapabilities.ForNormal(s, new DiscoverySnapshot()),
                true, enabled => Tuple.Create(false, (string)null)))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Left = -30000;
                form.ShowInTaskbar = false;
                var handle = form.Handle;
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var timer = (Timer)typeof(MainForm).GetField("_telemetryTimer", flags).GetValue(form);
                var menu = (ContextMenuStrip)typeof(MainForm).GetField("settingsMenu", flags).GetValue(form);
                TestAssert.Equal("Питание и ThrottleStop…", menu.Items[0].Text);
                TestAssert.Equal("Проверка Fn…", menu.Items[1].Text);
                TestAssert.True(!menu.Items[1].Enabled, "No HID checks in simulation.");
                TestAssert.True(!timer.Enabled && reads == 0, "Hidden startup is idle.");
                form.Show();
                Application.DoEvents();
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (reads == 0 && wait.ElapsedMilliseconds < 1000) Application.DoEvents();
                TestAssert.True(timer.Enabled && reads > 0, "Opening starts polling.");
                form.Hide();
                Application.DoEvents();
                TestAssert.True(!timer.Enabled, "Hiding stops polling.");
                form.Show();
                Application.DoEvents();
                TestAssert.True(timer.Enabled, "Opening again resumes polling.");
                form.Hide();
                var busy = typeof(MainForm).GetField("_telemetryBusy", flags);
                wait.Restart();
                while ((bool)busy.GetValue(form) && wait.ElapsedMilliseconds < 3000) Application.DoEvents();
                TestAssert.True(!(bool)busy.GetValue(form), "Pending read must settle while hidden.");
                form.ExitFromTray();
            }
            // Saving the first profile enables the next event, not the pending one.
            int saves = 0, notifications = 0;
            bool failSave = false, requestedNow = false;
            var fresh = AppSettings.CreateDefaults();
            using (var form = new MainForm(c, fresh, UiCapabilities.ForNormal(fresh, new DiscoverySnapshot()),
                false, enabled => Tuple.Create(false, (string)null),
                () => { if (failSave) throw new IOException("failed save"); saves++; }))
            {
                form.ProfilesSaved += now => { notifications++; requestedNow = now; };
                var first = new PowerProfiles { CommonThrottleStop = 2 };
                form.SaveProfiles(first, false, false);
                TestAssert.Equal(1, saves);
                TestAssert.Equal(1, notifications);
                TestAssert.True(!requestedNow && !fresh.ResumeEnabled, "Save for subsequent events.");
                failSave = true;
                form.SaveProfiles(new PowerProfiles(), true, true);
                TestAssert.Equal(1, notifications);
                TestAssert.True(fresh.Profiles == first && !fresh.ResumeEnabled, "Do not activate unsaved settings.");
                failSave = false;
                form.SaveProfiles(new PowerProfiles(), true, true);
                TestAssert.True(requestedNow && fresh.ResumeEnabled && notifications == 2, "Explicit immediate apply.");
                TestAssert.Equal(0, calls.Count);
            }
            TestAssert.True(!TrayApplicationContext.ShouldApplySnapshot(true, true, 0, 1), "Pre-save discovery cannot apply the new settings.");
            TestAssert.True(!TrayApplicationContext.ShouldApplySnapshot(false, true, 1, 1), "No apply was requested.");
            TestAssert.True(TrayApplicationContext.ShouldApplySnapshot(true, true, 1, 1), "Next event can apply the new settings.");
            TestAssert.True(c.Restore().Result, "AC restore");
            TestAssert.Equal("fan:Normal,plan:UltimatePerformance,boost:True,charge,Keyboard,Rear,ts:2", string.Join(",", calls));
            TestAssert.Equal("restore:True", log[0]);
            calls.Clear();
            source = PowerLineStatus.Offline;
            TestAssert.True(c.Restore().Result, "DC restore");
            TestAssert.Equal("fan:Quiet,plan:PowerSaver,boost:False,charge,Keyboard,Rear,ts:4", string.Join(",", calls));
            TestAssert.Equal(FanMode.Quiet, s.FanMode);
            TestAssert.Equal(1, starts);
            calls.Clear();
            source = PowerLineStatus.Unknown;
            TestAssert.True(!c.Restore().Result, "Unknown source must not choose a profile.");
            TestAssert.Equal(0, calls.Count);
            source = PowerLineStatus.Online;
            cooling = false;
            var cold = new ControlCoordinator(s, TimeSpan.FromSeconds(20), deps);
            TestAssert.True(!cold.Restore().Result, "Failed cooling must block launch.");
            TestAssert.Equal(1, starts);
            calls.Clear();
            TestAssert.True(!c.Restore().Result, "Double fan failure blocks boost, plan and TS.");
            TestAssert.Equal("fan:Normal,fan:Normal,charge,Keyboard,Rear", string.Join(",", calls));
            calls.Clear();
            cooling = true;
            deps.ApplyPowerPlan = p => { source = PowerLineStatus.Offline; return ok("flip"); };
            TestAssert.True(!c.Restore().Result, "Change during restoration.");
            TestAssert.Equal("fan:Normal,flip", string.Join(",", calls));
            calls.Clear();
            var gate = new TaskCompletionSource<FanApplyResult>();
            deps.ApplyFan = (mode, table) => gate.Task;
            deps.Deadline = timeout => Task.CompletedTask;
            TestAssert.True(!c.Restore().Result, "Timeout during fan write.");
            gate.SetResult(new FanApplyResult(true, true, 1, null));
            c.WaitForIdle().Wait();
            TestAssert.Equal(0, calls.Count);
        }

        internal static void RunAll()
        {
            CorruptSettingsArePreserved();
            TestPowerEvents();
            TestLanguage();
            DialogRoundTrip();
            TestAssert.True(FnDiagnostics.Decode(0x414, 0x7A3F, 0x84000004) != null, "Vendor fan report.");
            TestAssert.True(FnDiagnostics.Decode(0x414, 0x7A3F, 0x1800A004) != null, "Vendor lighting report.");
            TestAssert.True(FnDiagnostics.Decode(0x414, 0x7A3F, 0x88000004) != null, "AI mode report.");
            TestAssert.Equal(null, FnDiagnostics.Decode(0x414, 0x7A42, 0x84000004));
            TestAssert.Equal(null, FnDiagnostics.Decode(0x414, 0x7A3F, 0x00000000));
            int chosen = 1, clicks = 0;
            Action<int> select = i => { chosen = i; clicks++; };
            TestAssert.True(ThrottleStopProfiles.Select(0, () => 0, select, () => true).Succeeded, "No selection.");
            TestAssert.True(ThrottleStopProfiles.Select(1, () => chosen, select, () => true).Succeeded, "Unchanged.");
            TestAssert.True(!ThrottleStopProfiles.Select(4, () => chosen, select, () => false).Succeeded, "Conflict.");
            TestAssert.True(!ThrottleStopProfiles.Select(2, () => 0, select, () => true).Succeeded, "Unknown state.");
            TestAssert.Equal(0, clicks);
            TestAssert.True(ThrottleStopProfiles.Select(2, () => chosen, select, () => true).Succeeded, "Switch.");
            TestAssert.Equal(2, chosen);
            TestAssert.Equal(1, clicks);
            TestAssert.True(!ThrottleStopProfiles.Select(3, () => chosen, i => { }, () => true).Succeeded, "Unconfirmed.");
            TestAssert.True(!ThrottleStopProfiles.LocalPath(@"\\host\share\ThrottleStop.exe"), "Block network executable.");
            TestAssert.True(!ThrottleStopProfiles.LocalPath("ThrottleStop.exe"), "No relative paths.");
            TestAssert.True(!AorusControl.Program.VerifyCharge(ChargeLimit.Balanced, ChargePolicyState.Full).Succeeded, "Mismatched charge policy.");
            TestAssert.True(AorusControl.Program.VerifyCharge(ChargeLimit.Balanced, ChargePolicyState.Limited).Error != null, "Limited does not confirm 80%.");
            TestAssert.True(AorusControl.Program.VerifyCharge(ChargeLimit.Full, ChargePolicyState.Unknown).Error != null, "Do not overclaim charge readback.");
            TestAssert.True(ControlCoordinator.IsHighPerformance(PowerPlanMode.UltimatePerformance), "Max plan requires cooling.");
            TestAssert.True(!ControlCoordinator.IsHighPerformance(PowerPlanMode.Balanced), "Balanced must remain available.");
            TestAssert.Equal(false, MainForm.ShouldPoll(false, FormWindowState.Normal));
            TestAssert.Equal(false, MainForm.ShouldPoll(true, FormWindowState.Minimized));
            TestAssert.Equal(true, MainForm.ShouldPoll(true, FormWindowState.Normal));
            var stalled = new TaskCompletionSource<string>();
            bool killed = false;
            TestAssert.Equal(null, ProcessOutput.Read(stalled.Task, stalled.Task, ms => false, () => killed = true, 10));
            TestAssert.True(killed, "An unresponsive GPU query must not stall the polling loop.");
            TestAssert.Equal("45", ProcessOutput.Read(Task.FromResult("45"), Task.FromResult(""), ms => true, () => { }, 100));
            TestAssert.Equal(null, ProcessOutput.Read(Task.FromResult("45"), stalled.Task, ms => true, () => { }, 5));
            // A completed process does not guarantee that both redirected pipes have closed.
            TestAssert.Equal(null, ProcessOutput.Read(stalled.Task, Task.FromResult(""), ms => true, () => { }, 5));
            TestAssert.Equal("out", ProcessOutput.Read(Task.FromResult("out"), Task.FromResult("warning"), ms => true, () => { }, 100));
            var xml = new XmlDocument();
            xml.LoadXml(Autostart.BuildTaskXml(@"C:\Program Files\AorusControl\AorusControl.exe", "S-1-5-21-1-2-3-1001"));
            TestAssert.True(Autostart.IsCurrentTask(xml.OuterXml, @"C:\Program Files\AorusControl\AorusControl.exe", "S-1-5-21-1-2-3-1001"), "An up-to-date task must not be replaced.");
            TestAssert.True(!Autostart.IsCurrentTask(xml.OuterXml.Replace("PT0S", "PT72H"), @"C:\Program Files\AorusControl\AorusControl.exe", "S-1-5-21-1-2-3-1001"), "Migrate old limits.");
            var file = @"C:\Program Files\AorusControl\AorusControl.exe";
            var sid = "S-1-5-21-1-2-3-1001";
            TestAssert.True(!Autostart.MatchesTask(xml.OuterXml.Replace("--autostart", "--diagnose"), file, sid, false), "Wrong action.");
            TestAssert.True(!Autostart.MatchesTask(xml.OuterXml.Replace("LogonTrigger", "TimeTrigger"), file, sid, false), "Wrong trigger.");
            TestAssert.True(Autostart.MatchesTask(xml.OuterXml.Replace("PT0S", "PT72H"), file, sid, false), "Recognize earlier task.");
            TestAssert.Equal("PT0S", xml.GetElementsByTagName("ExecutionTimeLimit")[0]?.InnerText);
        }
    }
}
