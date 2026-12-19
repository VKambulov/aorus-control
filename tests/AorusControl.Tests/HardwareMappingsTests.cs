using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Threading;
using System.Threading.Tasks;

namespace AorusControl.Tests
{
    internal static class HardwareMappingsTests
    {
        internal static void RunAll()
        {
            ProfileAndFanEnumNamesAreStable();
            AllEnumsAndProfileDefinitionAreStable();
            FanTableLengthAndShapeAreValidated();
            FanTableCopiesInputAndOutput();
            FanTableMonotonicityAndPwmAreValidated();
            FanTableRequiresNonZeroPairAndKeepsZeroPairAsData();
            FanProfilesCatalogBehavesAsSpecified();
            SettingsRoundTripPreservesFanProfilesAndMigratesLegacy();
            SettingsRoundTripPreservesFanBytes();
            SettingsRoundTripPreservesThrottleStopLaunch();
            ConcurrentSettingsSavesAreSerialized();
            InvalidSettingsAreRejected();
            CorruptCurrentFallsBackWithoutOverwrite();
            InvalidCurrentAndPreviousReturnDefaultsWithoutOverwrite();
            RequiredXmlFieldsArePresenceAware();
            SaveReplacesCorruptCurrentWithValidDocument();
            SettingsPersistDesiredValuesOnly();
            LightingReportsAndBrightnessAreExact();
            LightingGateAndRetriesAreBounded();
            DiscoveryPolicyFailsClosed();
            ReadOnlyImportsAndDispatchAreBounded();
            Task5ProgramImportsFanTableWithoutChangingDesiredMode();
            CanaryDispatchIsClosed();
            CanarySafetyAndSequences();
            FanPresetSequencesAreExact();
            FanSequenceStopsAtFirstFailure();
            FanNvThermalFailureDoesNotStopSequence();
            FanImportRequiresImmediateByteEquality();
            FanCanaryNamesGatesAndFailsafeAreClosed();
            WmiTimeoutKeepsFanGateBusyUntilCompletion();
            AdapterWaitForIdleAsyncDrainsTimedOutCalls();
            FanDelayCannotBeSkipped();
            FanImportRequiresExplicitUiAndAppSaveCallbacks();
            StoredFanSnapshotVerificationIsStrictAndReadOnly();
            FanCanaryDoesNotApplyNormalWhenTargetNeverStarted();
            FanDynamicCanaryBlocksWithoutStoredSnapshot();
            FanCanaryLogsPartialStatusDistinctly();
            Task6ProfileMappingsAreExact();
            Task6ChargeAndDynamicBoostCallsAreTypedAndOrdered();
            Task6ChargePolicyReadbackIsHonest();
            WindowsPowerPlanResolveCreatesMissingCopies();
            Task6PowerOverlayAbiAndGateAreExact();
            Task6CpuApplyIsClosedAndSerialized();
            Task6CanaryNamesSequencesAndSafetyAreClosed();
            DynamicBoostCycleAppliesNormalWhenFanStateUnknown();
            Task6ProgramCannotDispatchInvalidOrDiagnosticCommands();
            CpuOcContractFactsAreExact();
            AppLogIsBoundedAndNonFatal();
            EmbeddedManifestDeclaresPerMonitorV2AndElevation();
        }

        private static void EmbeddedManifestDeclaresPerMonitorV2AndElevation()
        {
            var exePath = typeof(AorusControl.Program).Assembly.Location;
            TestAssert.True(File.Exists(exePath), "AorusControl.exe must exist at " + exePath + ".");

            var document = new XmlDocument();
            document.LoadXml(ReadEmbeddedManifestXml(exePath));

            var dpiAwareness = document.SelectSingleNode("//*[local-name()='dpiAwareness']");
            TestAssert.True(
                dpiAwareness != null &&
                dpiAwareness.InnerText.IndexOf("PerMonitorV2", StringComparison.Ordinal) >= 0,
                "Embedded manifest must declare dpiAwareness PerMonitorV2.");

            var dpiAware = document.SelectSingleNode("//*[local-name()='dpiAware']");
            TestAssert.True(
                dpiAware != null &&
                dpiAware.InnerText.IndexOf("true/pm", StringComparison.Ordinal) >= 0,
                "Embedded manifest must declare dpiAware true/pm.");

            var executionLevel = document.SelectSingleNode("//*[local-name()='requestedExecutionLevel']");
            var level = executionLevel == null || executionLevel.Attributes == null
                ? null
                : executionLevel.Attributes["level"];
            TestAssert.True(
                level != null && level.Value == "requireAdministrator",
                "Embedded manifest must keep requireAdministrator.");
        }

        private static string ReadEmbeddedManifestXml(string exePath)
        {
            const uint loadLibraryAsDatafile = 0x00000002;
            const int rtManifest = 24;
            const int manifestId = 1;

            var module = LoadLibraryEx(exePath, IntPtr.Zero, loadLibraryAsDatafile);
            if (module == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "LoadLibraryEx failed for " + exePath + ": " + Marshal.GetLastWin32Error() + ".");
            }

            try
            {
                var resource = FindResource(module, new IntPtr(manifestId), new IntPtr(rtManifest));
                if (resource == IntPtr.Zero)
                {
                    throw new InvalidOperationException("RT_MANIFEST id 1 was not found in " + exePath + ".");
                }

                var loaded = LoadResource(module, resource);
                var locked = LockResource(loaded);
                var size = SizeofResource(module, resource);
                if (loaded == IntPtr.Zero || locked == IntPtr.Zero || size == 0)
                {
                    throw new InvalidOperationException("RT_MANIFEST id 1 could not be read from " + exePath + ".");
                }

                var bytes = new byte[size];
                Marshal.Copy(locked, bytes, 0, (int)size);
                return Encoding.UTF8.GetString(bytes).Trim('\uFEFF', '\0');
            }
            finally
            {
                FreeLibrary(module);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LockResource(IntPtr resourceData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SizeofResource(IntPtr module, IntPtr resource);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);

        private static void LightingReportsAndBrightnessAreExact()
        {
            TestAssert.SequenceEqual(
                new byte[] { 0x00, 0x08, 0x00, 0x01, 0x01, 0x0A, 0x07, 0x01, 0xE3 },
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20));
            TestAssert.SequenceEqual(
                new byte[] { 0x00, 0x08, 0x00, 0x01, 0x05, 0x00, 0x07, 0xFF, 0xEB },
                AorusControl.Hardware.LightingController.BuildOffReport(AorusControl.LightingZone.Rear));
            TestAssert.SequenceEqual(
                new byte[] { 0x00, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF5 },
                AorusControl.Hardware.LightingController.BuildIdleTimeoutReport(true));
            TestAssert.SequenceEqual(
                new byte[] { 0x00, 0x0A, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF4 },
                AorusControl.Hardware.LightingController.BuildIdleTimeoutReport(false));

            for (var brightness = 0; brightness <= 100; brightness += 10)
            {
                var report = AorusControl.Hardware.LightingController.BuildStaticWhiteReport(
                    AorusControl.LightingZone.Keyboard,
                    brightness);
                TestAssert.Equal((byte)(brightness / 2), report[5]);
                TestAssert.Equal((byte)(0xFF - report.Skip(1).Take(7).Sum(value => value) % 256), report[8]);
            }

            TestAssert.Throws<ArgumentException>(() =>
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, -1));
            TestAssert.Throws<ArgumentException>(() =>
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 101));
            TestAssert.Throws<ArgumentException>(() =>
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 15));
            TestAssert.Throws<ArgumentException>(() =>
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport((AorusControl.LightingZone)99, 20));

            var settings = AorusControl.AppSettings.CreateDefaults();
            settings.KeyboardBrightness = 15;
            TestAssert.Throws<ArgumentException>(() => AorusControl.SettingsStore.Validate(settings));
            settings = AorusControl.AppSettings.CreateDefaults();
            settings.RearBrightness = 25;
            TestAssert.Throws<ArgumentException>(() => AorusControl.SettingsStore.Validate(settings));

            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                store.Save(AorusControl.AppSettings.CreateDefaults());
                var xml = File.ReadAllText(store.CurrentPath).Replace("<KeyboardBrightness>0</KeyboardBrightness>", "<KeyboardBrightness>15</KeyboardBrightness>");
                File.WriteAllText(store.CurrentPath, xml);
                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError != null, "Persisted non-step brightness must be rejected on Load().");
                TestAssert.True(!loaded.HasPersistedSettings, "Invalid non-step current settings must not be authoritative.");
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void LightingGateAndRetriesAreBounded()
        {
            var valid = new AorusControl.Hardware.HidCandidate(
                0x0414, 0x7A3F, 0xFF01, 1, 9, @"\\?\hid#keyboard");
            var wrongVendor = new AorusControl.Hardware.HidCandidate(
                0x1234, 0x7A3F, 0xFF01, 1, 9, @"\\?\hid#keyboard");
            var noPath = new AorusControl.Hardware.HidCandidate(0x0414, 0x7A3F, 0xFF01, 1, 9);
            var shortReport = new AorusControl.Hardware.HidCandidate(
                0x0414, 0x7A3F, 0xFF01, 1, 8, @"\\?\hid#keyboard");
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.FindSingleExactHidCandidate(
                new[] { valid }, AorusControl.Hardware.LightingController.KeyboardFingerprint) != null,
                "Exact HID fingerprint and opaque path must pass.");
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.FindSingleExactHidCandidate(
                new[] { valid, noPath }, AorusControl.Hardware.LightingController.KeyboardFingerprint) == null,
                "A pathless duplicate fingerprint must make the shared HID policy fail closed.");
            TestAssert.True(!AorusControl.Hardware.LightingController.IsApprovedCandidate(
                noPath, AorusControl.LightingZone.Keyboard),
                "Blank HID path must fail closed.");
            TestAssert.True(!AorusControl.Hardware.LightingController.IsApprovedCandidate(
                wrongVendor, AorusControl.LightingZone.Keyboard),
                "Wrong VID must fail closed.");
            TestAssert.True(!AorusControl.Hardware.LightingController.IsApprovedCandidate(
                shortReport, AorusControl.LightingZone.Keyboard),
                "Wrong feature report length must fail closed.");

            var attempts = 0;
            var writer = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    attempts++;
                    return Task.FromResult(attempts == 2
                        ? AorusControl.Hardware.LightingNativeResult.Success()
                        : AorusControl.Hardware.LightingNativeResult.Failure(5));
                },
                TimeSpan.FromMilliseconds(100));
            var result = writer.SetStaticWhite(AorusControl.LightingZone.Keyboard, 20);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.Confirmed, result.Status);
            TestAssert.Equal(2, attempts);
            TestAssert.Equal(2, result.Attempts);

            var completion = new TaskCompletionSource<AorusControl.Hardware.LightingNativeResult>();
            attempts = 0;
            writer = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    attempts++;
                    return completion.Task;
                },
                TimeSpan.FromMilliseconds(10));
            result = writer.SetOff(AorusControl.LightingZone.Keyboard);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.InFlight, result.Status);
            var blocked = writer.SetOff(AorusControl.LightingZone.Keyboard);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.InFlight, blocked.Status);
            TestAssert.Equal(1, attempts);
            completion.SetResult(AorusControl.Hardware.LightingNativeResult.Success());
            writer.WaitForIdle(TimeSpan.FromSeconds(1));
            result = writer.SetOff(AorusControl.LightingZone.Keyboard);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.Confirmed, result.Status);

            attempts = 0;
            writer = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    attempts++;
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Failure(7));
                },
                TimeSpan.FromMilliseconds(100));
            result = writer.SetStaticWhite(AorusControl.LightingZone.Keyboard, 20);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.Unknown, result.Status);
            TestAssert.Equal(2, attempts);
            TestAssert.Equal(2, result.Attempts);

            attempts = 0;
            var resolveCalls = 0;
            var nativeCalls = 0;
            writer = new AorusControl.Hardware.LightingWriter(
                zone => resolveCalls++ == 0 ? valid : null,
                (candidate, report) =>
                {
                    nativeCalls++;
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Failure(8));
                },
                TimeSpan.FromMilliseconds(100));
            result = writer.SetStaticWhite(AorusControl.LightingZone.Keyboard, 20);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.Unknown, result.Status);
            TestAssert.Equal(1, nativeCalls);
            TestAssert.Equal(1, result.Attempts);

            attempts = 0;
            writer = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    attempts++;
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.FailureBeforeNative(32));
                },
                TimeSpan.FromMilliseconds(100));
            result = writer.SetStaticWhite(AorusControl.LightingZone.Keyboard, 20);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.Rejected, result.Status);
            TestAssert.Equal(2, attempts);

            var gateCompletion = new TaskCompletionSource<AorusControl.Hardware.LightingNativeResult>();
            var processCalls = 0;
            var processWriter1 = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    processCalls++;
                    return gateCompletion.Task;
                },
                TimeSpan.FromMilliseconds(10),
                true,
                null);
            var processWriter2 = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    processCalls++;
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Success());
                },
                TimeSpan.FromMilliseconds(10),
                true,
                null);
            result = processWriter1.SetOff(AorusControl.LightingZone.Keyboard);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.InFlight, result.Status);
            result = processWriter2.SetOff(AorusControl.LightingZone.Keyboard);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.InFlight, result.Status);
            TestAssert.Equal(1, processCalls);
            gateCompletion.SetResult(AorusControl.Hardware.LightingNativeResult.Success());
            processWriter1.WaitForIdle(TimeSpan.FromSeconds(1));
            processWriter2.WaitForIdle(TimeSpan.FromSeconds(1));

            var lateCalled = 0;
            AorusControl.LightingZone lateZone = AorusControl.LightingZone.Rear;
            byte lateCommand = 0;
            var lateLength = 0;
            AorusControl.Hardware.LightingNativeResult lateResult = null;
            using (var lateObserved = new ManualResetEventSlim(false))
            {
            var lateCompletion = new TaskCompletionSource<AorusControl.Hardware.LightingNativeResult>();
            var lateWriter = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) => lateCompletion.Task,
                TimeSpan.FromMilliseconds(10),
                false,
                (zone, command, length, nativeResult) =>
                {
                    lateCalled++;
                    lateZone = zone;
                    lateCommand = command;
                    lateLength = length;
                    lateResult = nativeResult;
                    lateObserved.Set();
                });
            result = lateWriter.SetStaticWhite(AorusControl.LightingZone.Keyboard, 20);
            TestAssert.Equal(AorusControl.Hardware.LightingWriteStatus.InFlight, result.Status);
            lateCompletion.SetResult(AorusControl.Hardware.LightingNativeResult.Success());
            lateWriter.WaitForIdle(TimeSpan.FromSeconds(1));
            TestAssert.True(lateObserved.Wait(TimeSpan.FromSeconds(1)), "Late completion callback must run after native task release.");
            TestAssert.Equal(1, lateCalled);
            TestAssert.Equal(AorusControl.LightingZone.Keyboard, lateZone);
            TestAssert.Equal((byte)0x08, lateCommand);
            TestAssert.Equal(9, lateLength);
            TestAssert.True(lateResult != null && lateResult.Succeeded, "Late result must report completion without payload/path.");
            }
        }

        private static void ProfileAndFanEnumNamesAreStable()
        {
            TestAssert.SequenceEqual(
                new byte[] { 0, 1, 2, 3, 4 },
                Enum.GetValues(typeof(AorusControl.SystemProfile)).Cast<AorusControl.SystemProfile>()
                    .Select(value => (byte)value).ToArray());
            TestAssert.Equal("Creator,Turbo,Gaming,Meeting,QuietSaving", string.Join(",", Enum.GetNames(typeof(AorusControl.SystemProfile))));
            TestAssert.Equal("Normal,Gaming,Quiet,Turbo,DynamicCustom", string.Join(",", Enum.GetNames(typeof(AorusControl.FanMode))));
        }

        private static void AllEnumsAndProfileDefinitionAreStable()
        {
            TestAssert.Equal("Balanced,Performance,Saver", string.Join(",", Enum.GetNames(typeof(AorusControl.PowerOverlayMode))));
            TestAssert.Equal("Lifespan,Balanced,Full", string.Join(",", Enum.GetNames(typeof(AorusControl.ChargeLimit))));
            TestAssert.Equal("Unknown,Applying,Confirmed,Partial", string.Join(",", Enum.GetNames(typeof(AorusControl.ApplyState))));
            TestAssert.Equal(0, (int)AorusControl.SystemProfile.Creator);
            TestAssert.Equal(1, (int)AorusControl.SystemProfile.Turbo);
            TestAssert.Equal(2, (int)AorusControl.SystemProfile.Gaming);
            TestAssert.Equal(3, (int)AorusControl.SystemProfile.Meeting);
            TestAssert.Equal(4, (int)AorusControl.SystemProfile.QuietSaving);
            TestAssert.Equal(0, (int)AorusControl.FanMode.Normal);
            TestAssert.Equal(1, (int)AorusControl.FanMode.Gaming);
            TestAssert.Equal(2, (int)AorusControl.FanMode.Quiet);
            TestAssert.Equal(3, (int)AorusControl.FanMode.Turbo);
            TestAssert.Equal(4, (int)AorusControl.FanMode.DynamicCustom);
            TestAssert.Equal(0, (int)AorusControl.PowerOverlayMode.Balanced);
            TestAssert.Equal(1, (int)AorusControl.PowerOverlayMode.Performance);
            TestAssert.Equal(2, (int)AorusControl.PowerOverlayMode.Saver);
            TestAssert.Equal(100, (int)AorusControl.ChargeLimit.Full);
            TestAssert.Equal(80, (int)AorusControl.ChargeLimit.Balanced);
            TestAssert.Equal(60, (int)AorusControl.ChargeLimit.Lifespan);
            TestAssert.Equal(0, (int)AorusControl.ApplyState.Unknown);
            TestAssert.Equal(1, (int)AorusControl.ApplyState.Applying);
            TestAssert.Equal(2, (int)AorusControl.ApplyState.Confirmed);
            TestAssert.Equal(3, (int)AorusControl.ApplyState.Partial);

            var definition = new AorusControl.ProfileDefinition(
                AorusControl.SystemProfile.Gaming,
                "three",
                AorusControl.PowerOverlayMode.Balanced,
                true);
            TestAssert.Equal(AorusControl.SystemProfile.Gaming, definition.Profile);
            TestAssert.Equal("three", definition.CpuTarget);
            TestAssert.Equal(AorusControl.PowerOverlayMode.Balanced, definition.PowerOverlay);
            TestAssert.True(definition.DynamicBoostEnabled, "Profile definition must retain Dynamic Boost default.");
        }

        private static void FanTableLengthAndShapeAreValidated()
        {
            AorusControl.FanTableSnapshot snapshot;
            string error;
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(new byte[29], out snapshot, out error), "29-byte fan table must be rejected.");
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(new byte[31], out snapshot, out error), "31-byte fan table must be rejected.");

            var bytes = new byte[30];
            for (var index = 0; index < 15; index++)
            {
                bytes[index * 2] = (byte)(index * 5);
                bytes[index * 2 + 1] = (byte)(index * 10);
            }

            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out snapshot, out error), error);
            TestAssert.Equal(15, snapshot.Points.Count);
            TestAssert.Equal((byte)35, snapshot.Points[7].Temperature);
            TestAssert.Equal((byte)70, snapshot.Points[7].Pwm);
        }

        private static void FanTableMonotonicityAndPwmAreValidated()
        {
            var bytes = ValidFanBytes();
            AorusControl.FanTableSnapshot snapshot;
            string error;

            var decreasingTemperature = (byte[])bytes.Clone();
            decreasingTemperature[4] = 1;
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(decreasingTemperature, out snapshot, out error), "Decreasing temperature must be rejected.");

            var decreasingPwm = (byte[])bytes.Clone();
            decreasingPwm[5] = 1;
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(decreasingPwm, out snapshot, out error), "Decreasing PWM must be rejected.");

            var tooHighPwm = (byte[])bytes.Clone();
            tooHighPwm[1] = 230;
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(tooHighPwm, out snapshot, out error), "PWM above 229 must be rejected.");
        }

        private static void FanTableCopiesInputAndOutput()
        {
            var input = ValidFanBytes();
            AorusControl.FanTableSnapshot snapshot;
            string error;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(input, out snapshot, out error), error);

            input[0] = 200;
            TestAssert.Equal((byte)1, snapshot.Bytes[0]);

            var output = snapshot.Bytes;
            output[0] = 200;
            TestAssert.Equal((byte)1, snapshot.Bytes[0]);
        }

        private static void FanTableRequiresNonZeroPairAndKeepsZeroPairAsData()
        {
            AorusControl.FanTableSnapshot snapshot;
            string error;
            TestAssert.True(!AorusControl.FanTableSnapshot.TryCreate(new byte[30], out snapshot, out error), "All-zero fan table must be rejected.");

            var bytes = ValidFanBytes();
            bytes[0] = 0;
            bytes[1] = 0;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out snapshot, out error), error);
            TestAssert.Equal((byte)0, snapshot.Points[0].Temperature);
            TestAssert.Equal((byte)0, snapshot.Points[0].Pwm);
            TestAssert.Equal(30, snapshot.Bytes.Length);
        }

        private static void FanProfilesCatalogBehavesAsSpecified()
        {
            var settings = AorusControl.AppSettings.CreateDefaults();
            settings.FanTableBytes = ValidFanBytes();
            AorusControl.FanProfiles.MigrateLegacy(settings);
            TestAssert.Equal(1, settings.FanProfiles.Count);
            TestAssert.Equal(AorusControl.FanProfiles.ImportedId, settings.FanProfiles[0].Id);
            TestAssert.Equal("Свой", settings.FanProfiles[0].Name);
            TestAssert.Equal(AorusControl.FanProfiles.ImportedId, settings.ActiveFanProfileId);
            TestAssert.SequenceEqual(ValidFanBytes(), settings.FanProfiles[0].Bytes);

            AorusControl.FanProfiles.MigrateLegacy(settings);
            TestAssert.Equal(1, settings.FanProfiles.Count);

            var other = ValidFanBytes();
            other[29] = 60;
            AorusControl.FanProfiles.UpsertImported(settings, other);
            TestAssert.Equal(1, settings.FanProfiles.Count);
            TestAssert.Equal("Свой", settings.FanProfiles[0].Name);
            TestAssert.SequenceEqual(other, settings.FanProfiles[0].Bytes);

            string error;
            TestAssert.True(AorusControl.FanProfiles.TryRename(settings, AorusControl.FanProfiles.ImportedId, "Ночной", out error), error);
            AorusControl.FanProfiles.UpsertImported(settings, ValidFanBytes());
            TestAssert.Equal("Ночной", settings.FanProfiles[0].Name);
            TestAssert.SequenceEqual(ValidFanBytes(), settings.FanProfiles[0].Bytes);

            var draft = AorusControl.FanProfiles.CreateDraft(settings);
            TestAssert.Equal("Профиль 2", draft.Name);
            TestAssert.True(draft.Id != AorusControl.FanProfiles.ImportedId, "Draft must get a new id.");
            TestAssert.SequenceEqual(ValidFanBytes(), draft.Bytes);
            TestAssert.Equal(1, settings.FanProfiles.Count);

            TestAssert.True(AorusControl.FanProfiles.TryCommit(settings, draft, out error), error);
            TestAssert.Equal(2, settings.FanProfiles.Count);

            string nextActive;
            TestAssert.True(!AorusControl.FanProfiles.TryDelete(settings, "missing", out nextActive, out error), "Unknown id must fail.");
            TestAssert.True(AorusControl.FanProfiles.TryDelete(settings, draft.Id, out nextActive, out error), error);
            TestAssert.Equal(AorusControl.FanProfiles.ImportedId, nextActive);
            TestAssert.Equal(1, settings.FanProfiles.Count);
            TestAssert.True(!AorusControl.FanProfiles.TryDelete(settings, AorusControl.FanProfiles.ImportedId, out nextActive, out error), "Last profile must stay.");

            for (var index = 0; index < 5; index++)
            {
                TestAssert.True(AorusControl.FanProfiles.TryCommit(settings, AorusControl.FanProfiles.CreateDraft(settings), out error), error);
            }

            TestAssert.Equal(6, settings.FanProfiles.Count);
            TestAssert.True(!AorusControl.FanProfiles.TryCommit(settings, AorusControl.FanProfiles.CreateDraft(settings), out error), "Seventh profile must be rejected.");

            byte[] moved;
            TestAssert.True(AorusControl.FanProfiles.TryMovePoint(ValidFanBytes(), 3, 1, 200, out moved, out error), error);
            TestAssert.True(moved[6] >= moved[4], "Temperature must stay nondecreasing.");
            TestAssert.True(moved[7] >= moved[5], "PWM must stay nondecreasing.");
            TestAssert.True(moved[7] <= 229, "PWM must stay at or below 229.");

            TestAssert.True(AorusControl.FanProfiles.TryMovePoint(
                AorusControl.FanProfiles.DefaultRampBytes, 14, 100, 180, out moved, out error), error);
            TestAssert.SequenceEqual(AorusControl.FanProfiles.DefaultRampBytes, moved);

            var source = ValidFanBytes();
            TestAssert.True(AorusControl.FanProfiles.TryMovePoint(source, 3, 1, 200, out moved, out error), error);
            for (var index = 0; index < 15; index++)
            {
                if (index == 3)
                {
                    continue;
                }

                TestAssert.Equal(source[index * 2], moved[index * 2]);
                TestAssert.Equal(source[index * 2 + 1], moved[index * 2 + 1]);
            }

            byte[] placed;
            TestAssert.True(AorusControl.FanProfiles.TryPlacePoint(
                AorusControl.FanProfiles.DefaultRampBytes, 72, 160, out placed, out error), error);
            TestAssert.Equal(30, placed.Length);
            TestAssert.True(placed[24] != 100 || placed[25] != 229 || placed[26] != 100 || placed[27] != 229 ||
                placed[28] != 100 || placed[29] != 229, "A stacked slot must be used.");
            var found = false;
            for (var index = 0; index < 15; index++)
            {
                if (placed[index * 2] == 72)
                {
                    found = true;
                    TestAssert.True(placed[index * 2 + 1] >= 170 && placed[index * 2 + 1] <= 190, "Placed PWM must stay between neighbors.");
                }

                if (index > 0)
                {
                    TestAssert.True(placed[index * 2] >= placed[(index - 1) * 2], "Temperature must stay nondecreasing.");
                    TestAssert.True(placed[index * 2 + 1] >= placed[(index - 1) * 2 + 1], "PWM must stay nondecreasing.");
                }
            }

            TestAssert.True(found, "Placed temperature must appear.");
            TestAssert.True(!AorusControl.FanProfiles.TryPlacePoint(ValidFanBytes(), 50, 80, out placed, out error),
                "No stacked slot means no extra point.");

            var empty = AorusControl.AppSettings.CreateDefaults();
            var emptyDraft = AorusControl.FanProfiles.CreateDraft(empty);
            TestAssert.SequenceEqual(AorusControl.FanProfiles.DefaultRampBytes, emptyDraft.Bytes);
            TestAssert.Equal("45°C / 70", AorusControl.FanCurveEditorForm.FormatPointLabel(45, 70));
            TestAssert.Equal(3, AorusControl.FanCurveEditorForm.LargestStackCount(AorusControl.FanProfiles.DefaultRampBytes));
            TestAssert.Equal(
                "В куче ×3. ПКМ по графику — взять одну точку и поставить.",
                AorusControl.FanCurveEditorForm.FormatStackCaption(3));
            TestAssert.Equal(
                "Кучи нет. Совместите две точки, затем ПКМ поставит одну из них.",
                AorusControl.FanCurveEditorForm.FormatStackCaption(1));
        }

        private static void SettingsRoundTripPreservesFanProfilesAndMigratesLegacy()
        {
            var directory = NewTempDirectory();
            try
            {
                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.FanTableBytes = ValidFanBytes();
                AorusControl.FanProfiles.MigrateLegacy(settings);
                var draft = AorusControl.FanProfiles.CreateDraft(settings);
                string error;
                TestAssert.True(AorusControl.FanProfiles.TryCommit(settings, draft, out error), error);
                settings.FanMode = AorusControl.FanMode.DynamicCustom;
                settings.ActiveFanProfileId = draft.Id;
                settings.FanTableBytes = draft.Bytes;

                var store = new AorusControl.SettingsStore(directory);
                store.Save(settings);
                var loaded = store.Load().Settings;
                TestAssert.Equal(2, loaded.FanProfiles.Count);
                TestAssert.Equal(draft.Id, loaded.ActiveFanProfileId);
                TestAssert.Equal(draft.Name, AorusControl.FanProfiles.Find(loaded, draft.Id).Name);
                TestAssert.SequenceEqual(draft.Bytes, AorusControl.FanProfiles.Find(loaded, draft.Id).Bytes);
                TestAssert.SequenceEqual(ValidFanBytes(), AorusControl.FanProfiles.Find(loaded, AorusControl.FanProfiles.ImportedId).Bytes);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }

            directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var legacy = AorusControl.AppSettings.CreateDefaults();
                legacy.FanMode = AorusControl.FanMode.DynamicCustom;
                legacy.FanTableBytes = ValidFanBytes();
                store.Save(legacy);
                var migrated = store.Load().Settings;
                TestAssert.Equal(1, migrated.FanProfiles.Count);
                TestAssert.Equal(AorusControl.FanProfiles.ImportedId, migrated.FanProfiles[0].Id);
                TestAssert.Equal("Свой", migrated.FanProfiles[0].Name);
                TestAssert.Equal(AorusControl.FanProfiles.ImportedId, migrated.ActiveFanProfileId);
                TestAssert.SequenceEqual(ValidFanBytes(), migrated.FanTableBytes);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void SettingsRoundTripPreservesThrottleStopLaunch()
        {
            var directory = NewTempDirectory();
            try
            {
                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.LaunchThrottleStopOnStart = true;
                settings.ThrottleStopPath = @"C:\Tools\ThrottleStop.exe";
                var store = new AorusControl.SettingsStore(directory);
                store.Save(settings);
                var loaded = store.Load().Settings;
                TestAssert.Equal(true, loaded.LaunchThrottleStopOnStart);
                TestAssert.Equal(@"C:\Tools\ThrottleStop.exe", loaded.ThrottleStopPath);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }

            directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                store.Save(AorusControl.AppSettings.CreateDefaults());
                var document = new XmlDocument();
                document.LoadXml(File.ReadAllText(store.CurrentPath));
                var launch = document.DocumentElement["LaunchThrottleStopOnStart"];
                if (launch != null)
                {
                    document.DocumentElement.RemoveChild(launch);
                }

                var path = document.DocumentElement["ThrottleStopPath"];
                if (path != null)
                {
                    document.DocumentElement.RemoveChild(path);
                }

                File.WriteAllText(store.CurrentPath, document.OuterXml);
                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError == null, "Old settings without ThrottleStop fields must still load.");
                TestAssert.Equal(false, loaded.Settings.LaunchThrottleStopOnStart);
                TestAssert.Equal(null, loaded.Settings.ThrottleStopPath);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void SettingsRoundTripPreservesFanBytes()
        {
            var directory = NewTempDirectory();
            try
            {
                AorusControl.FanTableSnapshot snapshot;
                string error;
                var bytes = ValidFanBytes();
                TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out snapshot, out error), error);
                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.FanMode = AorusControl.FanMode.DynamicCustom;
                settings.FanTable = snapshot;

                var store = new AorusControl.SettingsStore(directory);
                store.Save(settings);
                var loaded = store.Load();

                TestAssert.True(loaded.CurrentError == null, "A valid current settings file must load without error.");
                TestAssert.True(loaded.HasPersistedSettings, "A valid current settings file must be authoritative.");
                TestAssert.True(loaded.Settings.FanTable != null, "Fan table must be restored.");
                TestAssert.SequenceEqual(bytes, loaded.Settings.FanTable.Bytes);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void InvalidSettingsAreRejected()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var settings = AorusControl.AppSettings.CreateDefaults();

                settings.FormatVersion = 99;
                TestAssert.Throws<ArgumentException>(() => store.Save(settings));
                settings = AorusControl.AppSettings.CreateDefaults();
                settings.Profile = (AorusControl.SystemProfile)99;
                TestAssert.Throws<ArgumentException>(() => store.Save(settings));
                settings = AorusControl.AppSettings.CreateDefaults();
                settings.KeyboardBrightness = 101;
                TestAssert.Throws<ArgumentException>(() => store.Save(settings));
                settings = AorusControl.AppSettings.CreateDefaults();
                settings.FanMode = AorusControl.FanMode.DynamicCustom;
                settings.FanTableBytes = new byte[30];
                TestAssert.Throws<ArgumentException>(() => store.Save(settings));
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void ConcurrentSettingsSavesAreSerialized()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var start = new ManualResetEventSlim(false);
                var saves = Enumerable.Range(0, 8).Select(index => Task.Run(() =>
                {
                    var settings = AorusControl.AppSettings.CreateDefaults();
                    settings.KeyboardBrightness = index * 10;
                    start.Wait();
                    store.Save(settings);
                })).ToArray();
                start.Set();
                Task.WaitAll(saves);

                var loaded = store.Load();
                TestAssert.True(loaded.HasPersistedSettings, "A concurrent save must leave one valid authoritative file.");
                TestAssert.True(loaded.Settings.KeyboardBrightness % 10 == 0, "The saved document must remain valid.");
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void CorruptCurrentFallsBackWithoutOverwrite()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var valid = AorusControl.AppSettings.CreateDefaults();
                valid.Profile = AorusControl.SystemProfile.Meeting;
                store.Save(valid);
                store.Save(AorusControl.AppSettings.CreateDefaults());
                var previousXml = File.ReadAllText(store.PreviousPath);
                File.WriteAllText(store.CurrentPath, "<not-valid>");

                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError != null, "Current import error must remain visible.");
                TestAssert.True(loaded.HasPersistedSettings, "A valid previous settings file must remain authoritative.");
                TestAssert.Equal(AorusControl.SystemProfile.Meeting, loaded.Settings.Profile);
                TestAssert.Equal("<not-valid>", File.ReadAllText(store.CurrentPath));
                TestAssert.Equal(previousXml, File.ReadAllText(store.PreviousPath));
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void InvalidCurrentAndPreviousReturnDefaultsWithoutOverwrite()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                File.WriteAllText(store.CurrentPath, "current-corrupt");
                File.WriteAllText(store.PreviousPath, "previous-corrupt");

                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError != null, "Current error must be reported.");
                TestAssert.True(loaded.PreviousError != null, "Previous error must be reported.");
                TestAssert.True(!loaded.HasPersistedSettings, "Invalid files must not become restore-authoritative.");
                TestAssert.Equal(AorusControl.SystemProfile.Creator, loaded.Settings.Profile);
                TestAssert.True(!loaded.Settings.KeyboardEnabled, "Fallback keyboard state must be safe-off.");
                TestAssert.Equal(0, loaded.Settings.KeyboardBrightness);
                TestAssert.True(!loaded.Settings.RearLightEnabled, "Fallback rear-light state must be safe-off.");
                TestAssert.Equal(0, loaded.Settings.RearBrightness);
                TestAssert.True(!loaded.Settings.KeyboardIdleOffEnabled, "Fallback idle-off state must be disabled.");
                TestAssert.True(!loaded.Settings.RestoreAfterSleep, "Fallback restore must be disabled.");
                TestAssert.Equal("current-corrupt", File.ReadAllText(store.CurrentPath));
                TestAssert.Equal("previous-corrupt", File.ReadAllText(store.PreviousPath));
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void RequiredXmlFieldsArePresenceAware()
        {
            var emptyDirectory = NewTempDirectory();
            try
            {
                var emptyStore = new AorusControl.SettingsStore(emptyDirectory);
                File.WriteAllText(emptyStore.CurrentPath, "<AppSettings />");

                var emptyResult = emptyStore.Load();
                TestAssert.True(emptyResult.CurrentError != null, "An empty settings document must be invalid.");
                TestAssert.True(!emptyResult.HasPersistedSettings, "An empty settings document must not be authoritative.");
                TestAssert.Equal("<AppSettings />", File.ReadAllText(emptyStore.CurrentPath));
            }
            finally
            {
                DeleteTempDirectory(emptyDirectory);
            }

            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var previousSettings = AorusControl.AppSettings.CreateDefaults();
                previousSettings.Profile = AorusControl.SystemProfile.Meeting;
                store.Save(previousSettings);
                store.Save(AorusControl.AppSettings.CreateDefaults());

                var partialDocument = new XmlDocument();
                partialDocument.LoadXml(File.ReadAllText(store.CurrentPath));
                var keyboardBrightness = partialDocument.DocumentElement["KeyboardBrightness"];
                if (keyboardBrightness == null)
                {
                    throw new InvalidOperationException("Expected XML element KeyboardBrightness.");
                }

                partialDocument.DocumentElement.RemoveChild(keyboardBrightness);
                var partialXml = partialDocument.OuterXml;
                File.WriteAllText(store.CurrentPath, partialXml);

                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError != null, "A missing required field must invalidate current settings.");
                TestAssert.True(loaded.HasPersistedSettings, "Valid previous settings must be loaded after partial current corruption.");
                TestAssert.Equal(AorusControl.SystemProfile.Meeting, loaded.Settings.Profile);
                TestAssert.Equal(partialXml, File.ReadAllText(store.CurrentPath));
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void SaveReplacesCorruptCurrentWithValidDocument()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                store.Save(AorusControl.AppSettings.CreateDefaults());
                File.WriteAllText(store.CurrentPath, "corrupt-current");
                File.WriteAllText(store.PreviousPath, "preserve-previous");

                store.Save(AorusControl.AppSettings.CreateDefaults());

                var loaded = store.Load();
                TestAssert.True(loaded.CurrentError == null, "Valid save must replace a corrupt current file.");
                TestAssert.Equal(AorusControl.SystemProfile.Creator, loaded.Settings.Profile);
                TestAssert.True(!File.Exists(store.TempPath), "Save must not leave a temp file.");
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void SettingsPersistDesiredValuesOnly()
        {
            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.Profile = AorusControl.SystemProfile.Turbo;
                settings.KeyboardEnabled = false;
                settings.KeyboardBrightness = 40;
                store.Save(settings);
                var xml = File.ReadAllText(store.CurrentPath);
                TestAssert.True(xml.Contains("Turbo"), "Desired profile must be serialized.");
                TestAssert.True(!xml.Contains("Confirmed"), "Session confirmed state must not be serialized.");
                TestAssert.True(!xml.Contains("Applying"), "Session applying state must not be serialized.");
                TestAssert.True(!xml.Contains("Partial"), "Session partial state must not be serialized.");
                TestAssert.True(!xml.Contains("BlockState"), "Session block state must not be serialized.");
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void DiscoveryPolicyFailsClosed()
        {
            var supported = SupportedDiscovery();
            var policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.ModelSupported, "The exact supported model must be accepted.");
            TestAssert.True(policy.FansWriteAvailable, "Complete fan metadata must enable only the fan block.");
            TestAssert.True(policy.ChargeWriteAvailable, "Complete charge metadata must enable only the charge block.");
            TestAssert.True(policy.DynamicBoostWriteAvailable, "Dynamic Boost metadata must enable only Dynamic Boost.");
            TestAssert.True(policy.WmiReadBackAvailable, "Available getter metadata and an instance must permit read-back.");
            TestAssert.True(!policy.ChargeReadBackAvailable, "Charge read-back must require the exact GetChargePolicy method.");
            supported.WmiGetMethods.Add("GetChargePolicy");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.ChargeWriteAvailable && policy.ChargeReadBackAvailable, "Exact charge getter metadata must enable charge read-back without changing write policy.");
            supported.WmiGetMethods.Remove("GetChargePolicy");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.ChargeWriteAvailable && !policy.ChargeReadBackAvailable, "Missing charge getter must not disable charge writes.");
            TestAssert.True(!policy.KeyboardWriteAvailable && !policy.RearWriteAvailable, "Task 3 must not enable lighting writes before observed fingerprints are recorded.");
            TestAssert.True(policy.CpuApplyAvailable, "An accepted CPUOC contract must enable only CPU apply.");

            supported.Model = "Other model";
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(!policy.AnyVendorWriteAvailable, "An unsupported model must block every vendor write.");

            supported = SupportedDiscovery();
            supported.WmiSetMethods.Remove("SetNvThermalTarget");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.FansWriteAvailable, "Missing optional GPU target must not block fans.");

            supported = SupportedDiscovery();
            supported.WmiSetMethods.Remove("SetFixedFanSpeed");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(!policy.FansWriteAvailable && policy.ChargeWriteAvailable && policy.DynamicBoostWriteAvailable, "A missing fan method must disable only fans.");

            supported = SupportedDiscovery();
            supported.WmiSetInstanceAvailable = false;
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(!policy.FansWriteAvailable && !policy.ChargeWriteAvailable && !policy.DynamicBoostWriteAvailable, "No setter instance must disable all setter-dependent blocks.");

            supported = SupportedDiscovery();
            supported.WmiSetMethods.Remove("SetChargeStop");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.FansWriteAvailable && !policy.ChargeWriteAvailable && policy.DynamicBoostWriteAvailable, "A missing charge method must disable only charging.");

            supported = SupportedDiscovery();
            supported.WmiSetMethods.Remove("SetDynamicBoostStatus");
            supported.WmiGetInstanceAvailable = false;
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.FansWriteAvailable && policy.ChargeWriteAvailable && !policy.DynamicBoostWriteAvailable, "A missing Dynamic Boost method must disable only Dynamic Boost.");
            TestAssert.True(!policy.WmiReadBackAvailable, "Missing getter instances must not create a confirmed read-back state.");

            supported = SupportedDiscovery();
            supported.CpuOc = AorusControl.Hardware.CpuOcProbeResult.Unsupported("bad hash");
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(!policy.CpuApplyAvailable && policy.FansWriteAvailable, "Unsupported CPUOC must disable only CPU apply.");

            supported = SupportedDiscovery();
            supported.Processes = AorusControl.Hardware.ProcessProbeState.GccRunning;
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.DiagnosticsAvailable && !policy.AnyVendorWriteAvailable, "GCC must block writes but not diagnostics.");

            supported = SupportedDiscovery();
            supported.Processes = AorusControl.Hardware.ProcessProbeState.OpenRgbRunning;
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.DiagnosticsAvailable && !policy.AnyVendorWriteAvailable, "OpenRGB must block writes but not diagnostics.");

            supported = SupportedDiscovery();
            supported.Processes = AorusControl.Hardware.ProcessProbeState.Unknown;
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.DiagnosticsAvailable && !policy.AnyVendorWriteAvailable, "An unknown process result must keep diagnostics available and block writes.");

            var fingerprint = new AorusControl.Hardware.HidFingerprint(0x0414, 0x7A3F, 0xFF00, 1, 9);
            var single = new[] { new AorusControl.Hardware.HidCandidate(0x0414, 0x7A3F, 0xFF00, 1, 9, @"\\?\hid#keyboard") };
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.FindSingleExactHidCandidate(single, fingerprint) != null, "One exact HID fingerprint must be selectable.");
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.FindSingleExactHidCandidate(new AorusControl.Hardware.HidCandidate[0], fingerprint) == null, "No HID match must fail closed.");
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.FindSingleExactHidCandidate(new[] { single[0], single[0] }, fingerprint) == null, "Ambiguous HID matches must fail closed.");

            var rawPath = @"\\?\hid#private-device-path";
            supported = SupportedDiscovery();
            supported.KeyboardCandidates.Add(new AorusControl.Hardware.HidCandidate(0x0414, 0x7A3F, 0xFF01, 1, 9, rawPath));
            var report = AorusControl.Hardware.DeviceDiscovery.BuildReport(supported);
            TestAssert.True(!report.Contains(rawPath), "HID paths must never appear in a diagnostic report.");
            TestAssert.True(report.Contains("0414:7A3F usagePage=65281 usage=1 featureLength=9"), "Numeric HID fingerprint must remain visible.");
            var logDetail = AorusControl.Hardware.DeviceDiscovery.BuildLogDetail(supported);
            TestAssert.True(!logDetail.Contains(rawPath), "HID paths must never appear in structured diagnostics logging.");
            TestAssert.True(logDetail.Contains("wmiSetClass=True") && logDetail.Contains("SetFanIndexValue"), "Structured diagnostics logging must retain WMI capability metadata.");
            TestAssert.True(logDetail.Contains("fanTable=unavailable") && logDetail.Contains("probeErrorCount=0"), "Structured diagnostics logging must retain bounded fan-table and error status.");

            supported = SupportedDiscovery();
            supported.KeyboardCandidates.Add(new AorusControl.Hardware.HidCandidate(0x0414, 0x7A3F, 0xFF01, 1, 9, @"\\?\hid#keyboard"));
            supported.RearCandidates.Add(new AorusControl.Hardware.HidCandidate(0x0414, 0x7A42, 0xFF01, 1, 9, @"\\?\hid#rear"));
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(supported);
            TestAssert.True(policy.KeyboardWriteAvailable && policy.RearWriteAvailable, "Observed Task 3 fingerprints must require exact usage and feature length.");

            supported = SupportedDiscovery();
            supported.KeyboardCandidates.Add(single[0]);
            supported.RearCandidates.Add(new AorusControl.Hardware.HidCandidate(0x0414, 0x7A42, 0xFF00, 2, 9, @"\\?\hid#rear"));
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(
                supported,
                fingerprint,
                new AorusControl.Hardware.HidFingerprint(0x0414, 0x7A42, 0xFF00, 2, 9));
            TestAssert.True(policy.KeyboardWriteAvailable && policy.RearWriteAvailable, "Observed full fingerprints must enable their own blocks.");
            supported.KeyboardCandidates.Clear();
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(
                supported,
                fingerprint,
                new AorusControl.Hardware.HidFingerprint(0x0414, 0x7A42, 0xFF00, 2, 9));
            TestAssert.True(!policy.KeyboardWriteAvailable && policy.RearWriteAvailable, "Missing keyboard must disable keyboard only.");
            supported.KeyboardCandidates.Add(single[0]);
            supported.RearCandidates.Clear();
            policy = AorusControl.Hardware.DeviceDiscovery.EvaluatePolicy(
                supported,
                fingerprint,
                new AorusControl.Hardware.HidFingerprint(0x0414, 0x7A42, 0xFF00, 2, 9));
            TestAssert.True(policy.KeyboardWriteAvailable && !policy.RearWriteAvailable, "Missing rear bar must disable rear lighting only.");
        }

        private static void ReadOnlyImportsAndDispatchAreBounded()
        {
            var fanTableReader = typeof(AorusControl.Hardware.DeviceDiscovery).GetMethod(
                "ReadFanTableCandidate",
                BindingFlags.Static | BindingFlags.NonPublic,
                null,
                Type.EmptyTypes,
                null);
            TestAssert.True(fanTableReader != null, "Import must expose a narrow parameterless fan-table reader.");
            TestAssert.Equal(typeof(AorusControl.FanTableSnapshot), fanTableReader.ReturnType);
            TestAssert.Equal(0, fanTableReader.GetParameters().Length);

            AorusControl.FanTableSnapshot snapshot;
            string error;
            var valid = ValidFanBytes();
            TestAssert.True(AorusControl.Hardware.DeviceDiscovery.TryValidateFanTableCandidate(
                RegistryHive.CurrentUser,
                @"SOFTWARE\GCC",
                "CustomFanTable",
                RegistryValueKind.Binary,
                valid,
                out snapshot,
                out error), error);
            TestAssert.True(!AorusControl.Hardware.DeviceDiscovery.TryValidateFanTableCandidate(
                RegistryHive.CurrentUser,
                @"SOFTWARE\GCC",
                "Other",
                RegistryValueKind.Binary,
                valid,
                out snapshot,
                out error), "Only CustomFanTable is importable.");
            TestAssert.True(!AorusControl.Hardware.DeviceDiscovery.TryValidateFanTableCandidate(
                RegistryHive.CurrentUser,
                @"SOFTWARE\GCC",
                "CustomFanTable",
                RegistryValueKind.String,
                valid,
                out snapshot,
                out error), "Only binary registry data is importable.");

            TestAssert.Equal(AorusControl.ProgramMode.Normal, AorusControl.Program.ParseArguments(new string[0]));
            TestAssert.Equal(AorusControl.ProgramMode.Diagnose, AorusControl.Program.ParseArguments(new[] { "--diagnose" }));
            TestAssert.Equal(AorusControl.ProgramMode.Invalid, AorusControl.Program.ParseArguments(new[] { "--DIAGNOSE" }));
            TestAssert.Equal(AorusControl.ProgramMode.Invalid, AorusControl.Program.ParseArguments(new[] { "--diagnose", "extra" }));

            var diagnostics = 0;
            var normalStartup = 0;
            var output = 0;
            var logs = 0;
            var exitCode = AorusControl.Program.Run(
                new[] { "--diagnose" },
                () => { diagnostics++; return SupportedDiscovery(); },
                () => normalStartup++,
                value => output++,
                (operation, detail, duration, errorCode) => { logs++; return null; },
                value => { throw new InvalidOperationException("canary must not dispatch"); });
            TestAssert.Equal(0, exitCode);
            TestAssert.Equal(1, diagnostics);
            TestAssert.Equal(0, normalStartup);
            TestAssert.True(output > 0, "Diagnostics must print a report.");
            TestAssert.Equal(1, logs);

            diagnostics = 0;
            normalStartup = 0;
            exitCode = AorusControl.Program.Run(
                new[] { "unexpected" },
                () => { diagnostics++; return SupportedDiscovery(); },
                () => normalStartup++,
                value => output++,
                (operation, detail, duration, errorCode) => { logs++; return null; },
                value => { throw new InvalidOperationException("canary must not dispatch"); });
            TestAssert.Equal(2, exitCode);
            TestAssert.Equal(0, diagnostics);
            TestAssert.Equal(0, normalStartup);

            var discoveryCalls = 0;
            var discoverySnapshot = AorusControl.Hardware.DeviceDiscovery.Collect(() =>
            {
                discoveryCalls++;
                return SupportedDiscovery();
            });
            TestAssert.Equal(1, discoveryCalls);
            TestAssert.Equal("AORUS 15X ASF", discoverySnapshot.Model);

        }

        private static void Task5ProgramImportsFanTableWithoutChangingDesiredMode()
        {
            TestAssert.Equal(
                AorusControl.ProgramMode.ImportFanTable,
                AorusControl.Program.ParseArguments(new[] { "--import-fan-table", "--acknowledge-settings-write" }));
            TestAssert.Equal(
                AorusControl.ProgramMode.Invalid,
                AorusControl.Program.ParseArguments(new[] { "--import-fan-table" }));
            TestAssert.Equal(
                AorusControl.ProgramMode.Invalid,
                AorusControl.Program.ParseArguments(new[] { "--import-fan-table", "--acknowledge-settings-write", "extra" }));

            AorusControl.FanTableSnapshot candidate;
            string error;
            var bytes = ValidFanBytes();
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out candidate, out error), error);

            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.FanMode = AorusControl.FanMode.Gaming;
                store.Save(settings);

                var reads = 0;
                var normalCalls = 0;
                var diagnostics = 0;
                var canaries = 0;
                var logs = 0;
                var output = new List<string>();
                var exitCode = AorusControl.Program.Run(
                    new[] { "--import-fan-table", "--acknowledge-settings-write" },
                    () =>
                    {
                        diagnostics++;
                        return SupportedDiscovery();
                    },
                    () => normalCalls++,
                    value => output.Add(value),
                    (operation, detail, duration, errorCode) =>
                    {
                        logs++;
                        return null;
                    },
                    scenario =>
                    {
                        canaries++;
                        return 0;
                    },
                    () =>
                    {
                        reads++;
                        return candidate;
                    },
                    store);

                TestAssert.Equal(0, exitCode);
                TestAssert.Equal(2, reads);
                TestAssert.Equal(0, normalCalls);
                TestAssert.Equal(0, diagnostics);
                TestAssert.Equal(0, canaries);
                TestAssert.Equal(0, logs);
                TestAssert.True(output.Any(value => value.Contains("30 bytes")), "Import must show a 30-byte summary.");
                TestAssert.True(output.Any(value => value.Contains(BitConverter.ToString(bytes))), "Import must show exact fan-table bytes.");

                var persisted = store.Load().Settings;
                TestAssert.Equal(AorusControl.FanMode.Gaming, persisted.FanMode);
                TestAssert.SequenceEqual(bytes, persisted.FanTableBytes);
                TestAssert.Equal(1, persisted.FanProfiles.Count);
                TestAssert.Equal(AorusControl.FanProfiles.ImportedId, persisted.FanProfiles[0].Id);
                TestAssert.Equal("Свой", persisted.FanProfiles[0].Name);
                TestAssert.SequenceEqual(bytes, persisted.FanProfiles[0].Bytes);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void CanaryDispatchIsClosed()
        {
            AorusControl.CanaryScenario scenario;
            TestAssert.True(AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-keyboard-cycle", "--acknowledge-hardware-write" },
                out scenario), "The exact keyboard canary shape must parse.");
            TestAssert.Equal(AorusControl.CanaryScenario.LightingKeyboardCycle, scenario);
            TestAssert.True(AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-rear-cycle", "--acknowledge-hardware-write" },
                out scenario), "The exact rear canary shape must parse.");
            TestAssert.Equal(AorusControl.CanaryScenario.LightingRearCycle, scenario);
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-keyboard-cycle", "--acknowledge-hardware-write", "extra" },
                out scenario), "Extra canary arguments must be rejected.");
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-keyboard-cycle" },
                out scenario), "Missing acknowledge flag must be rejected.");
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-keyboard-cycle", "--acknowledge-hardware-write", "--diagnose" },
                out scenario), "Reordered/extra flags must be rejected.");
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "lighting-unknown", "--acknowledge-hardware-write" },
                out scenario), "Unknown canary names must be rejected.");

            TestAssert.Equal(AorusControl.ProgramMode.Canary, AorusControl.Program.ParseArguments(
                new[] { "--canary", "lighting-idle-enable", "--acknowledge-hardware-write" }));
            TestAssert.Equal(AorusControl.ProgramMode.Invalid, AorusControl.Program.ParseArguments(
                new[] { "--canary", "lighting-idle-enable", "--acknowledge-hardware-write", "extra" }));

            var canaryCalls = 0;
            var normalCalls = 0;
            var discoveryCalls = 0;
            var outputCalls = 0;
            var logCalls = 0;
            var exitCode = AorusControl.Program.Run(
                new[] { "--canary", "lighting-idle-enable", "--acknowledge-hardware-write" },
                () => { discoveryCalls++; return SupportedDiscovery(); },
                () => normalCalls++,
                value => outputCalls++,
                (operation, detail, duration, errorCode) => { logCalls++; return null; },
                value => { canaryCalls++; return 0; });
            TestAssert.Equal(0, exitCode);
            TestAssert.Equal(1, canaryCalls);
            TestAssert.Equal(0, normalCalls);
            TestAssert.Equal(0, discoveryCalls);
            TestAssert.Equal(0, outputCalls);
            TestAssert.Equal(0, logCalls);

            exitCode = AorusControl.Program.Run(
                new string[0],
                () => { discoveryCalls++; return SupportedDiscovery(); },
                () => normalCalls++,
                value => outputCalls++,
                (operation, detail, duration, errorCode) => { logCalls++; return null; },
                value => { canaryCalls++; return 1; });
            TestAssert.Equal(0, exitCode);
            TestAssert.Equal(1, normalCalls);
            TestAssert.Equal(1, canaryCalls);

            var writes = new System.Collections.Generic.List<string>();
            var valid = new AorusControl.Hardware.HidCandidate(
                0x0414, 0x7A3F, 0xFF01, 1, 9, @"\\?\hid#keyboard");
            var writer = new AorusControl.Hardware.LightingWriter(
                zone => valid,
                (candidate, report) =>
                {
                    writes.Add(string.Join(",", report));
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Success());
                },
                TimeSpan.FromMilliseconds(100));
            var dependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = () =>
                {
                    var snapshot = SupportedDiscovery();
                    snapshot.KeyboardCandidates.Add(valid);
                    return snapshot;
                },
                Writer = writer,
                WriteLog = (operation, detail, duration, errorCode) => null,
                Delay = duration => { }
            };
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle,
                dependencies));
            TestAssert.Equal(3, writes.Count);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20),
                writes.SelectMany(value => value.Split(',').Select(byte.Parse)).Take(9).ToArray());
        }

        private static void CanarySafetyAndSequences()
        {
            var keyboard = new AorusControl.Hardware.HidCandidate(
                0x0414, 0x7A3F, 0xFF01, 1, 9, @"\\?\hid#keyboard");
            var rear = new AorusControl.Hardware.HidCandidate(
                0x0414, 0x7A42, 0xFF01, 1, 9, @"\\?\hid#rear");
            var writes = new System.Collections.Generic.List<byte[]>();
            var logs = new System.Collections.Generic.List<string>();
            var delays = 0;
            var discoverCalls = 0;
            var discovery = SupportedDiscovery();
            discovery.KeyboardCandidates.Add(keyboard);
            discovery.RearCandidates.Add(rear);
            var writer = new AorusControl.Hardware.LightingWriter(
                zone => zone == AorusControl.LightingZone.Rear ? rear : keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Success());
                },
                TimeSpan.FromMilliseconds(100));
            var dependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = () =>
                {
                    discoverCalls++;
                    return discovery;
                },
                Writer = writer,
                WriteLog = (operation, detail, duration, errorCode) =>
                {
                    logs.Add(operation + ":" + detail);
                    return null;
                },
                Delay = duration => delays++
            };

            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(3, writes.Count);
            TestAssert.Equal(2, delays);
            TestAssert.Equal(4, discoverCalls);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20), writes[0]);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildOffReport(AorusControl.LightingZone.Keyboard), writes[1]);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20), writes[2]);
            TestAssert.True(logs.All(value => !value.Contains(keyboard.Path) && !value.Contains(rear.Path)), "Canary logs must not contain HID paths.");
            TestAssert.True(logs.All(value => !value.Contains(string.Join(",", writes[0]))), "Canary logs must not contain raw payloads.");

            writes.Clear();
            delays = 0;
            discoverCalls = 0;
            logs.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingRearCycle, dependencies));
            TestAssert.Equal(3, writes.Count);
            TestAssert.Equal(2, delays);
            TestAssert.Equal(4, discoverCalls);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Rear, 20), writes[0]);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildOffReport(AorusControl.LightingZone.Rear), writes[1]);

            writes.Clear();
            discoverCalls = 0;
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingIdleEnable, dependencies));
            TestAssert.Equal(1, writes.Count);
            TestAssert.Equal(2, discoverCalls);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildIdleTimeoutReport(true), writes[0]);
            writes.Clear();
            discoverCalls = 0;
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingIdleDisable, dependencies));
            TestAssert.Equal(1, writes.Count);
            TestAssert.Equal(2, discoverCalls);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildIdleTimeoutReport(false), writes[0]);

            var blockedStates = new[]
            {
                AorusControl.Hardware.ProcessProbeState.GccRunning,
                AorusControl.Hardware.ProcessProbeState.OpenRgbRunning,
                AorusControl.Hardware.ProcessProbeState.Unknown
            };
            foreach (var processState in blockedStates)
            {
                writes.Clear();
                discovery = LightingDiscovery(keyboard, null);
                discovery.Processes = processState;
                dependencies.Discover = () => discovery;
                TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                    AorusControl.CanaryScenario.LightingIdleEnable, dependencies));
                TestAssert.Equal(0, writes.Count);
            }

            writes.Clear();
            discovery = LightingDiscovery(keyboard, null);
            discovery.Model = "Other model";
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingIdleEnable, dependencies));
            TestAssert.Equal(0, writes.Count);

            writes.Clear();
            discovery = LightingDiscovery(keyboard, null);
            discovery.KeyboardEnumerationComplete = false;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingIdleEnable, dependencies));
            TestAssert.Equal(0, writes.Count);

            foreach (var candidateSet in new[]
            {
                new AorusControl.Hardware.HidCandidate[0],
                new[] { keyboard, keyboard },
                new[] { new AorusControl.Hardware.HidCandidate(0x0414, 0x7A3F, 0xFF01, 1, 9) }
            })
            {
                writes.Clear();
                discovery = SupportedDiscovery();
                discovery.KeyboardCandidates.AddRange(candidateSet);
                dependencies.Discover = () => discovery;
                TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                    AorusControl.CanaryScenario.LightingIdleEnable, dependencies));
                TestAssert.Equal(0, writes.Count);
            }

            writes.Clear();
            logs.Clear();
            dependencies.Discover = () => SupportedLightingDiscovery(keyboard, null);
            dependencies.WriteLog = (operation, detail, duration, errorCode) => "log failed";
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(0, writes.Count);
            dependencies.WriteLog = (operation, detail, duration, errorCode) => null;

            var directDiscovery = 0;
            var directLogs = 0;
            var directWrites = writes.Count;
            dependencies.Discover = () =>
            {
                directDiscovery++;
                return SupportedLightingDiscovery(keyboard, null);
            };
            dependencies.WriteLog = (operation, detail, duration, errorCode) =>
            {
                directLogs++;
                return null;
            };
            TestAssert.Equal(2, AorusControl.CanaryRunner.Run(
                (AorusControl.CanaryScenario)99, dependencies));
            TestAssert.Equal(2, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.None, dependencies));
            TestAssert.Equal(0, directDiscovery);
            TestAssert.Equal(0, directLogs);
            TestAssert.Equal(directWrites, writes.Count);

            var sequence = new System.Collections.Generic.Queue<AorusControl.Hardware.LightingNativeResult>(new[]
            {
                AorusControl.Hardware.LightingNativeResult.Failure(1),
                AorusControl.Hardware.LightingNativeResult.Failure(1),
                AorusControl.Hardware.LightingNativeResult.Success()
            });
            writes.Clear();
            writer = new AorusControl.Hardware.LightingWriter(
                zone => keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return Task.FromResult(sequence.Dequeue());
                },
                TimeSpan.FromMilliseconds(100));
            dependencies.Writer = writer;
            discovery = SupportedLightingDiscovery(keyboard, null);
            dependencies.Discover = () => discovery;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(3, writes.Count);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20), writes[2]);

            sequence = new System.Collections.Generic.Queue<AorusControl.Hardware.LightingNativeResult>(new[]
            {
                AorusControl.Hardware.LightingNativeResult.Success(),
                AorusControl.Hardware.LightingNativeResult.Failure(3),
                AorusControl.Hardware.LightingNativeResult.Failure(3),
                AorusControl.Hardware.LightingNativeResult.Success()
            });
            writes.Clear();
            writer = new AorusControl.Hardware.LightingWriter(
                zone => keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return Task.FromResult(sequence.Dequeue());
                },
                TimeSpan.FromMilliseconds(100));
            dependencies.Writer = writer;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(4, writes.Count);
            TestAssert.SequenceEqual(
                AorusControl.Hardware.LightingController.BuildStaticWhiteReport(AorusControl.LightingZone.Keyboard, 20), writes[3]);

            sequence = new System.Collections.Generic.Queue<AorusControl.Hardware.LightingNativeResult>(new[]
            {
                AorusControl.Hardware.LightingNativeResult.Success(),
                AorusControl.Hardware.LightingNativeResult.Success(),
                AorusControl.Hardware.LightingNativeResult.Failure(2),
                AorusControl.Hardware.LightingNativeResult.Failure(2)
            });
            writes.Clear();
            writer = new AorusControl.Hardware.LightingWriter(
                zone => keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return Task.FromResult(sequence.Dequeue());
                },
                TimeSpan.FromMilliseconds(100));
            dependencies.Writer = writer;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(4, writes.Count);

            var pending = new TaskCompletionSource<AorusControl.Hardware.LightingNativeResult>();
            writes.Clear();
            writer = new AorusControl.Hardware.LightingWriter(
                zone => keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return pending.Task;
                },
                TimeSpan.FromMilliseconds(10));
            dependencies.Writer = writer;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(1, writes.Count);
            pending.SetResult(AorusControl.Hardware.LightingNativeResult.Success());
            writer.WaitForIdle(TimeSpan.FromSeconds(1));

            var postWriteLog = 0;
            writes.Clear();
            writer = new AorusControl.Hardware.LightingWriter(
                zone => keyboard,
                (candidate, report) =>
                {
                    writes.Add((byte[])report.Clone());
                    return Task.FromResult(AorusControl.Hardware.LightingNativeResult.Success());
                },
                TimeSpan.FromMilliseconds(100));
            dependencies.Writer = writer;
            dependencies.WriteLog = (operation, detail, duration, errorCode) =>
                ++postWriteLog == 2 ? "post-write logging failed" : null;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.LightingKeyboardCycle, dependencies));
            TestAssert.Equal(3, writes.Count);
        }

        private static void FanPresetSequencesAreExact()
        {
            AssertFanSequence(
                AorusControl.FanMode.Gaming,
                new[] { "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetNvThermalTarget" },
                new ushort[] { 0, 0, 1, 0 });
            AssertFanSequence(
                AorusControl.FanMode.Quiet,
                new[] { "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetNvThermalTarget" },
                new ushort[] { 0, 0, 0, 1 });
            AssertFanSequence(
                AorusControl.FanMode.Normal,
                new[] { "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetNvThermalTarget" },
                new ushort[] { 0, 0, 0, 0 });

            var turboWrites = new System.Collections.Generic.List<RecordedFanWrite>();
            var turbo = new AorusControl.Hardware.FanController(
                (method, arguments) =>
                {
                    turboWrites.Add(new RecordedFanWrite(method, arguments));
                    return Task.FromResult(0);
                },
                duration => { });
            var turboResult = turbo.Apply(AorusControl.FanMode.Turbo, null);
            TestAssert.True(turboResult.Succeeded, "Turbo sequence must succeed with a recording delegate.");
            TestAssert.Equal(6, turboWrites.Count);
            TestAssert.Equal("SetAutoFanStatus", turboWrites[0].Method);
            TestAssert.Equal("SetNvThermalTarget", turboWrites[1].Method);
            TestAssert.Equal("SetFixedFanSpeed", turboWrites[2].Method);
            TestAssert.Equal("SetGPUFanDuty", turboWrites[3].Method);
            TestAssert.Equal("SetStepFanStatus", turboWrites[4].Method);
            TestAssert.Equal("SetFixedFanStatus", turboWrites[5].Method);
            for (var index = 0; index < turboWrites.Count; index++)
            {
                if (index < 2 || index == 4 || index == 5)
                {
                    TestAssert.Equal(typeof(ushort), turboWrites[index].Arguments["Data"].GetType());
                }
                else
                {
                    TestAssert.Equal(typeof(byte), turboWrites[index].Arguments["Data"].GetType());
                    TestAssert.Equal((byte)229, (byte)turboWrites[index].Arguments["Data"]);
                }
            }

            var dynamicWrites = new System.Collections.Generic.List<RecordedFanWrite>();
            var delays = new System.Collections.Generic.List<TimeSpan>();
            AorusControl.FanTableSnapshot snapshot;
            string error;
            var bytes = ValidFanBytes();
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out snapshot, out error), error);
            var dynamic = new AorusControl.Hardware.FanController(
                (method, arguments) =>
                {
                    dynamicWrites.Add(new RecordedFanWrite(method, arguments));
                    return Task.FromResult(0);
                },
                duration => delays.Add(duration));
            var dynamicResult = dynamic.Apply(AorusControl.FanMode.DynamicCustom, snapshot);
            TestAssert.True(dynamicResult.Succeeded, "Dynamic sequence must succeed with a recording delegate.");
            TestAssert.Equal(19, dynamicWrites.Count);
            TestAssert.Equal("SetFixedFanStatus", dynamicWrites[0].Method);
            TestAssert.Equal("SetStepFanStatus", dynamicWrites[1].Method);
            TestAssert.Equal("SetAutoFanStatus", dynamicWrites[2].Method);
            TestAssert.Equal("SetNvThermalTarget", dynamicWrites[3].Method);
            for (var index = 0; index < 15; index++)
            {
                var write = dynamicWrites[index + 4];
                TestAssert.Equal("SetFanIndexValue", write.Method);
                TestAssert.Equal(3, write.Arguments.Count);
                TestAssert.True(write.Arguments.ContainsKey("Index"), "Dynamic index argument must be named Index.");
                TestAssert.True(write.Arguments.ContainsKey("Temperture"), "Dynamic temperature argument must retain firmware spelling.");
                TestAssert.True(write.Arguments.ContainsKey("Value"), "Dynamic PWM argument must be named Value.");
                TestAssert.Equal(typeof(byte), write.Arguments["Index"].GetType());
                TestAssert.Equal((byte)index, (byte)write.Arguments["Index"]);
                TestAssert.Equal(bytes[index * 2], (byte)write.Arguments["Temperture"]);
                TestAssert.Equal(bytes[index * 2 + 1], (byte)write.Arguments["Value"]);
            }

            foreach (var available in new[] { false, true })
            {
                var indices = new System.Collections.Generic.List<byte>();
                var attempts = 0;
                var probe = new AorusControl.Hardware.FanController((method, args) =>
                {
                    if (method == "SetNvThermalTarget")
                    {
                        attempts++;
                        throw new InvalidOperationException("Общий сбой.");
                    }
                    if (method == "SetFanIndexValue") indices.Add((byte)args["Index"]);
                    return Task.FromResult(0);
                }, duration => { });
                var applied = probe.ApplyAsync(AorusControl.FanMode.DynamicCustom, snapshot, available).GetAwaiter().GetResult();
                TestAssert.True(applied.Succeeded && !string.IsNullOrWhiteSpace(applied.Error), "Keep the curve and diagnostic.");
                TestAssert.Equal(available ? 1 : 0, attempts);
                TestAssert.Equal(18, applied.WritesCompleted);
                TestAssert.Equal(15, indices.Count);
                for (byte i = 0; i < 15; i++) TestAssert.Equal(i, indices[i]);
            }
            TestAssert.Equal(15, delays.Count);
            TestAssert.True(delays.All(value => value == TimeSpan.FromMilliseconds(50)), "Every dynamic point must use a 50 ms delay.");
        }

        private static void AssertFanSequence(
            AorusControl.FanMode mode,
            string[] expectedMethods,
            ushort[] expectedData)
        {
            var writes = new System.Collections.Generic.List<RecordedFanWrite>();
            var fan = new AorusControl.Hardware.FanController(
                (method, arguments) =>
                {
                    writes.Add(new RecordedFanWrite(method, arguments));
                    return Task.FromResult(0);
                },
                duration => { });
            var result = fan.Apply(mode, null);
            TestAssert.True(result.Succeeded, mode + " sequence must succeed with a recording delegate.");
            TestAssert.Equal(expectedMethods.Length, writes.Count);
            for (var index = 0; index < expectedMethods.Length; index++)
            {
                TestAssert.Equal(expectedMethods[index], writes[index].Method);
                TestAssert.Equal(typeof(ushort), writes[index].Arguments["Data"].GetType());
                TestAssert.Equal(expectedData[index], (ushort)writes[index].Arguments["Data"]);
            }
        }

        private static void FanSequenceStopsAtFirstFailure()
        {
            var writes = new System.Collections.Generic.List<RecordedFanWrite>();
            var fan = new AorusControl.Hardware.FanController(
                (method, arguments) =>
                {
                    writes.Add(new RecordedFanWrite(method, arguments));
                    if (writes.Count == 3)
                    {
                        throw new InvalidOperationException("recorded failure");
                    }

                    return Task.FromResult(0);
                },
                duration => { });
            var result = fan.Apply(AorusControl.FanMode.Gaming, null);
            TestAssert.True(!result.Succeeded, "A failed fan write must not report success.");
            TestAssert.True(result.AnyWriteOccurred, "A failed call is still an attempted hardware write.");
            TestAssert.Equal(2, result.WritesCompleted);
            TestAssert.Equal(3, writes.Count);
        }

        private static void FanNvThermalFailureDoesNotStopSequence()
        {
            var writes = new System.Collections.Generic.List<string>();
            var fan = new AorusControl.Hardware.FanController(
                (method, arguments) =>
                {
                    writes.Add(method);
                    if (method == "SetNvThermalTarget")
                    {
                        throw new InvalidOperationException("nv thermal failed");
                    }

                    return Task.FromResult(0);
                },
                duration => { });
            var result = fan.Apply(AorusControl.FanMode.Turbo, null);
            TestAssert.True(result.Succeeded, "Turbo must continue after SetNvThermalTarget failure.");
            TestAssert.Equal("nv thermal failed", result.Error);
            var withoutTarget = new System.Collections.Generic.List<string>();
            var limited = new AorusControl.Hardware.FanController((method, arguments) =>
            {
                withoutTarget.Add(method);
                return Task.FromResult(0);
            }, duration => { });
            var quiet = limited.ApplyAsync(AorusControl.FanMode.Quiet, null, false).GetAwaiter().GetResult();
            TestAssert.True(quiet.Succeeded && !string.IsNullOrWhiteSpace(quiet.Error), "Optional target unavailable.");
            TestAssert.Equal("SetFixedFanStatus,SetStepFanStatus,SetAutoFanStatus", string.Join(",", withoutTarget));
            TestAssert.Equal(5, result.WritesCompleted);
            TestAssert.Equal(6, writes.Count);
            TestAssert.Equal("SetAutoFanStatus", writes[0]);
            TestAssert.Equal("SetNvThermalTarget", writes[1]);
            TestAssert.Equal("SetFixedFanSpeed", writes[2]);
            TestAssert.Equal("SetGPUFanDuty", writes[3]);
            TestAssert.Equal("SetStepFanStatus", writes[4]);
            TestAssert.Equal("SetFixedFanStatus", writes[5]);
        }

        private static void FanImportRequiresImmediateByteEquality()
        {
            AorusControl.FanTableSnapshot first;
            AorusControl.FanTableSnapshot second;
            string error;
            var bytes = ValidFanBytes();
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out first, out error), error);
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(bytes, out second, out error), error);
            var reads = 0;
            var displayed = 0;
            var saved = 0;
            var confirmed = AorusControl.Hardware.FanController.ConfirmImport(
                () => ++reads == 1 ? first : second,
                candidate => displayed++,
                candidate =>
                {
                    saved++;
                    TestAssert.SequenceEqual(bytes, candidate.Bytes);
                });
            TestAssert.True(confirmed.Confirmed, "Matching immediate reads must confirm import.");
            TestAssert.Equal(2, reads);
            TestAssert.Equal(1, displayed);
            TestAssert.Equal(1, saved);

            var changed = (byte[])bytes.Clone();
            changed[29]++;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(changed, out second, out error), error);
            reads = 0;
            displayed = 0;
            saved = 0;
            confirmed = AorusControl.Hardware.FanController.ConfirmImport(
                () => ++reads == 1 ? first : second,
                candidate => displayed++,
                candidate => saved++);
            TestAssert.True(!confirmed.Confirmed, "Changed immediate reads must block import confirmation.");
            TestAssert.Equal(2, reads);
            TestAssert.Equal(1, displayed);
            TestAssert.Equal(0, saved);
        }

        private static void FanCanaryNamesGatesAndFailsafeAreClosed()
        {
            AorusControl.CanaryScenario scenario;
            TestAssert.True(AorusControl.CanaryRunner.TryParseName("fan-normal", out scenario), "fan-normal must be allowlisted.");
            TestAssert.Equal(AorusControl.CanaryScenario.FanNormal, scenario);
            TestAssert.True(AorusControl.CanaryRunner.TryParseName("fan-quiet-cycle", out scenario), "fan-quiet-cycle must be allowlisted.");
            TestAssert.Equal(AorusControl.CanaryScenario.FanQuietCycle, scenario);
            TestAssert.True(AorusControl.CanaryRunner.TryParseName("fan-gaming-cycle", out scenario), "fan-gaming-cycle must be allowlisted.");
            TestAssert.Equal(AorusControl.CanaryScenario.FanGamingCycle, scenario);
            TestAssert.True(AorusControl.CanaryRunner.TryParseName("fan-turbo-cycle", out scenario), "fan-turbo-cycle must be allowlisted.");
            TestAssert.Equal(AorusControl.CanaryScenario.FanTurboCycle, scenario);
            TestAssert.True(AorusControl.CanaryRunner.TryParseName("fan-dynamic-cycle", out scenario), "fan-dynamic-cycle must be allowlisted.");
            TestAssert.Equal(AorusControl.CanaryScenario.FanDynamicCycle, scenario);
            TestAssert.True(!AorusControl.CanaryRunner.TryParseName("fan-dynamic-cycle-with-bytes", out scenario), "Dynamic bytes must not be accepted from a name.");

            var modes = new System.Collections.Generic.List<AorusControl.FanMode>();
            var delays = new System.Collections.Generic.List<TimeSpan>();
            var discoverCalls = 0;
            var dependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = () =>
                {
                    discoverCalls++;
                    return SupportedDiscovery();
                },
                ApplyFan = (mode, snapshot) =>
                {
                    modes.Add(mode);
                    return new AorusControl.FanApplyResult(true, true, 1, null);
                },
                WriteLog = (operation, detail, duration, errorCode) => null,
                Delay = duration => delays.Add(duration)
            };

            var checks = 0;
            var thermalCalls = 0;
            var fanSteps = 0;
            var optional = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = () =>
                {
                    var current = SupportedDiscovery();
                    if (++checks > 1) current.WmiSetMethods.Remove("SetNvThermalTarget");
                    return current;
                },
                FanController = new AorusControl.Hardware.FanController((method, args) =>
                {
                    if (method == "SetNvThermalTarget") thermalCalls++;
                    if (method == "SetAutoFanStatus") fanSteps++;
                    return Task.FromResult(0);
                }, duration => { }),
                WriteLog = (operation, detail, duration, errorCode) => null,
                Delay = duration => { }
            };
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanQuietCycle, optional));
            TestAssert.Equal(2, checks);
            TestAssert.Equal(2, fanSteps);
            TestAssert.Equal(1, thermalCalls);
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanNormal, dependencies));
            TestAssert.Equal(1, modes.Count);
            TestAssert.Equal(AorusControl.FanMode.Normal, modes[0]);
            TestAssert.Equal(0, delays.Count);
            TestAssert.Equal(1, discoverCalls);

            modes.Clear();
            delays.Clear();
            discoverCalls = 0;
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanTurboCycle, dependencies));
            TestAssert.Equal(2, modes.Count);
            TestAssert.Equal(AorusControl.FanMode.Turbo, modes[0]);
            TestAssert.Equal(AorusControl.FanMode.Normal, modes[1]);
            TestAssert.Equal(1, delays.Count);
            TestAssert.Equal(TimeSpan.FromMilliseconds(250), delays[0]);
            TestAssert.Equal(2, discoverCalls);

            AorusControl.FanTableSnapshot first;
            AorusControl.FanTableSnapshot second;
            string error;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(ValidFanBytes(), out first, out error), error);
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(ValidFanBytes(), out second, out error), error);
            var reads = 0;
            modes.Clear();
            delays.Clear();
            discoverCalls = 0;
            dependencies.ReadFanTable = () => ++reads == 1 ? first : second;
            dependencies.DisplayFanTable = candidate => { };
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanDynamicCycle, dependencies));
            TestAssert.Equal(2, reads);
            TestAssert.Equal(3, discoverCalls);
            TestAssert.Equal(2, modes.Count);
            TestAssert.Equal(AorusControl.FanMode.DynamicCustom, modes[0]);
            TestAssert.Equal(AorusControl.FanMode.Normal, modes[1]);

            modes.Clear();
            dependencies.ReadFanTable = null;
            dependencies.ApplyFan = (mode, snapshot) =>
            {
                modes.Add(mode);
                return mode == AorusControl.FanMode.Gaming
                    ? new AorusControl.FanApplyResult(false, true, 2, "target failed")
                    : new AorusControl.FanApplyResult(true, true, 4, null);
            };
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanGamingCycle, dependencies));
            TestAssert.Equal(2, modes.Count);
            TestAssert.Equal(AorusControl.FanMode.Gaming, modes[0]);
            TestAssert.Equal(AorusControl.FanMode.Normal, modes[1]);

            modes.Clear();
            dependencies.Discover = () =>
            {
                var blocked = SupportedDiscovery();
                blocked.Processes = AorusControl.Hardware.ProcessProbeState.OpenRgbRunning;
                return blocked;
            };
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.FanQuietCycle, dependencies));
            TestAssert.Equal(0, modes.Count);
        }

        private static void WmiTimeoutKeepsFanGateBusyUntilCompletion()
        {
            var nativeCompletion = new TaskCompletionSource<object>();
            var calls = 0;
            var wmi = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromMilliseconds(20),
                (method, arguments) =>
                {
                    calls++;
                    return calls == 1 ? nativeCompletion.Task : Task.FromResult<object>(null);
                });

            var first = wmi.WriteAsync(
                "SetFixedFanStatus",
                new System.Collections.Generic.Dictionary<string, object> { { "Data", (ushort)0 } });
            TestAssert.True(SpinUntil(() => calls == 1, TimeSpan.FromSeconds(1)), "The first WMI delegate must start.");
            try
            {
                first.Wait(TimeSpan.FromSeconds(1));
            }
            catch (AggregateException)
            {
                // The five-second-style deadline is intentionally represented by a timeout in this short test.
            }

            var second = wmi.WriteAsync(
                "SetFixedFanStatus",
                new System.Collections.Generic.Dictionary<string, object> { { "Data", (ushort)0 } });
            Thread.Sleep(40);
            TestAssert.Equal(1, calls);
            nativeCompletion.SetResult(null);
            TestAssert.True(second.Wait(TimeSpan.FromSeconds(1)), "The second call must start only after the first underlying call completes.");
            TestAssert.Equal(2, calls);
        }

        private static void AdapterWaitForIdleAsyncDrainsTimedOutCalls()
        {
            var wmiPending = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            var wmi = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromMilliseconds(20),
                (method, arguments) => wmiPending.Task);
            try
            {
                wmi.WriteAsync(
                    "SetFixedFanStatus",
                    new Dictionary<string, object> { { "Data", (ushort)0 } }).GetAwaiter().GetResult();
            }
            catch (TimeoutException)
            {
            }

            var wmiDrain = wmi.WaitForIdleAsync();
            TestAssert.True(!wmiDrain.IsCompleted, "WMI drain must wait for the timed-out underlying call.");
            wmiPending.SetResult(null);
            TestAssert.True(wmiDrain.Wait(TimeSpan.FromSeconds(1)), "WMI drain must complete after underlying completion.");

            var overlayPending = new TaskCompletionSource<uint>(TaskCreationOptions.RunContinuationsAsynchronously);
            var overlay = new AorusControl.Hardware.PowerOverlay(
                TimeSpan.FromMilliseconds(20),
                guid => overlayPending.Task,
                () => Task.FromResult(Tuple.Create(
                    (uint)0,
                    AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Balanced))));
            TestAssert.Equal(false, TryApplyOverlay(overlay, AorusControl.PowerOverlayMode.Balanced));
            var overlayDrain = overlay.WaitForIdleAsync();
            TestAssert.True(!overlayDrain.IsCompleted, "Overlay drain must wait for the timed-out underlying call.");
            overlayPending.SetResult(0);
            TestAssert.True(overlayDrain.Wait(TimeSpan.FromSeconds(1)), "Overlay drain must complete after underlying completion.");

            var cpuPending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var approved = AorusControl.Hardware.CpuOcContractFacts.Approved();
            TestAssert.Equal(false, TryApplyCpu(
                "two",
                () => approved.Copy(),
                () => new object(),
                (instance, arguments) => cpuPending.Task,
                TimeSpan.FromMilliseconds(20)));
            var cpuDrain = AorusControl.Hardware.CpuProfileController.WaitForIdleAsync();
            TestAssert.True(!cpuDrain.IsCompleted, "CPUOC drain must wait for the timed-out underlying call.");
            cpuPending.SetResult(0);
            TestAssert.True(cpuDrain.Wait(TimeSpan.FromSeconds(1)), "CPUOC drain must complete after underlying completion.");
        }

        private static void FanDelayCannotBeSkipped()
        {
            Func<string, System.Collections.Generic.IDictionary<string, object>, Task> write =
                (method, arguments) => Task.FromResult(0);
            TestAssert.Throws<ArgumentNullException>(() =>
                new AorusControl.Hardware.FanController(write, null));
        }

        private static void FanImportRequiresExplicitUiAndAppSaveCallbacks()
        {
            AorusControl.FanTableSnapshot snapshot;
            string error;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(ValidFanBytes(), out snapshot, out error), error);

            var missingDisplay = AorusControl.Hardware.FanController.ConfirmImport(
                () => snapshot,
                null,
                candidate => { });
            TestAssert.True(!missingDisplay.Confirmed, "Import must require an explicit preview/display callback.");

            var missingSave = AorusControl.Hardware.FanController.ConfirmImport(
                () => snapshot,
                candidate => { },
                null);
            TestAssert.True(!missingSave.Confirmed, "Import must require an explicit app-owned save callback.");

            var reads = 0;
            var displayed = 0;
            var saved = 0;
            var stableStored = AorusControl.Hardware.FanController.ConfirmImport(
                () =>
                {
                    reads++;
                    return snapshot;
                },
                candidate => displayed++,
                candidate => saved++);
            TestAssert.True(stableStored.Confirmed, "A stable app-owned snapshot must confirm after two reads.");
            TestAssert.Equal(2, reads);
            TestAssert.Equal(1, displayed);
            TestAssert.Equal(1, saved);
        }

        private static void StoredFanSnapshotVerificationIsStrictAndReadOnly()
        {
            AorusControl.FanTableSnapshot snapshot;
            AorusControl.FanTableSnapshot changed;
            string error;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(ValidFanBytes(), out snapshot, out error), error);
            var changedBytes = ValidFanBytes();
            changedBytes[29]++;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(changedBytes, out changed, out error), error);

            var missingDisplay = AorusControl.Hardware.FanController.ConfirmStoredSnapshot(
                () => snapshot,
                null);
            TestAssert.True(!missingDisplay.Confirmed, "Stored snapshot verification must require a preview callback.");

            var missingReads = 0;
            var missingDisplayCalls = 0;
            var missingSnapshot = AorusControl.Hardware.FanController.ConfirmStoredSnapshot(
                () =>
                {
                    missingReads++;
                    return null;
                },
                candidate => missingDisplayCalls++);
            TestAssert.True(!missingSnapshot.Confirmed, "A missing persisted snapshot must block verification.");
            TestAssert.Equal(1, missingReads);
            TestAssert.Equal(0, missingDisplayCalls);

            var changedReads = 0;
            var changedDisplayCalls = 0;
            var changedSnapshot = AorusControl.Hardware.FanController.ConfirmStoredSnapshot(
                () => ++changedReads == 1 ? snapshot : changed,
                candidate => changedDisplayCalls++);
            TestAssert.True(!changedSnapshot.Confirmed, "A changed persisted snapshot must block verification.");
            TestAssert.Equal(2, changedReads);
            TestAssert.Equal(1, changedDisplayCalls);

            var stableReads = 0;
            var stableDisplayCalls = 0;
            var stableSnapshot = AorusControl.Hardware.FanController.ConfirmStoredSnapshot(
                () =>
                {
                    stableReads++;
                    return snapshot;
                },
                candidate =>
                {
                    stableDisplayCalls++;
                    TestAssert.SequenceEqual(snapshot.Bytes, candidate.Bytes);
                });
            TestAssert.True(stableSnapshot.Confirmed, "A stable persisted snapshot must confirm.");
            TestAssert.Equal(2, stableReads);
            TestAssert.Equal(1, stableDisplayCalls);
        }

        private static void FanCanaryDoesNotApplyNormalWhenTargetNeverStarted()
        {
            var applyCalls = 0;
            var discoverCalls = 0;
            var gateDependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = () =>
                {
                    discoverCalls++;
                    var snapshot = SupportedDiscovery();
                    if (discoverCalls == 1)
                    {
                        snapshot.Processes = AorusControl.Hardware.ProcessProbeState.OpenRgbRunning;
                    }

                    return snapshot;
                },
                ApplyFan = (mode, snapshot) =>
                {
                    applyCalls++;
                    return new AorusControl.FanApplyResult(true, true, 1, null);
                },
                WriteLog = (operation, detail, duration, errorCode) => null,
                Delay = duration => { }
            };
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.FanQuietCycle,
                gateDependencies));
            TestAssert.Equal(0, applyCalls);

            AorusControl.FanTableSnapshot first;
            AorusControl.FanTableSnapshot changed;
            string error;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(ValidFanBytes(), out first, out error), error);
            var changedBytes = ValidFanBytes();
            changedBytes[29]++;
            TestAssert.True(AorusControl.FanTableSnapshot.TryCreate(changedBytes, out changed, out error), error);

            applyCalls = 0;
            discoverCalls = 0;
            var reads = 0;
            gateDependencies.Discover = () =>
            {
                discoverCalls++;
                return SupportedDiscovery();
            };
            gateDependencies.ReadFanTable = () => ++reads == 1 ? first : changed;
            gateDependencies.DisplayFanTable = candidate => { };
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.FanDynamicCycle,
                gateDependencies));
            TestAssert.Equal(0, applyCalls);
        }

        private static void FanDynamicCanaryBlocksWithoutStoredSnapshot()
        {
            var applyCalls = 0;
            var reads = 0;
            var displays = 0;
            var dependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = SupportedDiscovery,
                ApplyFan = (mode, snapshot) =>
                {
                    applyCalls++;
                    return new AorusControl.FanApplyResult(true, true, 1, null);
                },
                ReadFanTable = () =>
                {
                    reads++;
                    return null;
                },
                DisplayFanTable = candidate => displays++,
                WriteLog = (operation, detail, duration, errorCode) => null,
                Delay = duration => { }
            };

            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.FanDynamicCycle,
                dependencies));
            TestAssert.Equal(1, reads);
            TestAssert.Equal(0, displays);
            TestAssert.Equal(0, applyCalls);
        }

        private static void FanCanaryLogsPartialStatusDistinctly()
        {
            var logs = new System.Collections.Generic.List<string>();
            var dependencies = new AorusControl.CanaryRunner.Dependencies
            {
                Discover = SupportedDiscovery,
                ApplyFan = (mode, snapshot) => new AorusControl.FanApplyResult(false, true, 1, "partial target"),
                WriteLog = (operation, detail, duration, errorCode) =>
                {
                    logs.Add(operation + ":" + detail);
                    return null;
                },
                Delay = duration => { }
            };

            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(
                AorusControl.CanaryScenario.FanNormal,
                dependencies));
            TestAssert.True(logs.Any(value => value.Contains("status=Partial")), "Partial fan results must be logged as Partial, not Unknown.");
            TestAssert.True(!logs.Any(value => value.Contains("status=unknown")), "Partial fan results must remain distinct from Unknown.");
        }

        private static bool SpinUntil(Func<bool> condition, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (!condition() && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(1);
            }

            return condition();
        }

        private sealed class RecordedFanWrite
        {
            internal RecordedFanWrite(string method, System.Collections.Generic.IDictionary<string, object> arguments)
            {
                Method = method;
                Arguments = new System.Collections.Generic.Dictionary<string, object>(arguments, StringComparer.Ordinal);
            }

            internal string Method { get; private set; }

            internal System.Collections.Generic.Dictionary<string, object> Arguments { get; private set; }
        }

        private static void CpuOcContractFactsAreExact()
        {
            var facts = AorusControl.Hardware.CpuOcContractFacts.Approved();
            TestAssert.True(AorusControl.Hardware.CpuProfileController.ValidateContractFacts(facts).AcceptedContract, "All approved CPUOC facts must be required.");
            AssertCpuOcRejected(facts, value => value.SimpleName = "Other");
            AssertCpuOcRejected(facts, value => value.FileVersion = "0.0.0.0");
            AssertCpuOcRejected(facts, value => value.ProductVersion = "0.0.0.0");
            AssertCpuOcRejected(facts, value => value.AssemblyVersion = "0.0.0.0");
            AssertCpuOcRejected(facts, value => value.Sha256 = "00");
            AssertCpuOcRejected(facts, value => value.ReflectionOnly = false);
            AssertCpuOcRejected(facts, value => value.HasPublicCpuType = false);
            AssertCpuOcRejected(facts, value => value.HasPublicParameterlessConstructor = false);
            AssertCpuOcRejected(facts, value => value.DeclaredPublicInstanceOcCount = 2);
            AssertCpuOcRejected(facts, value => value.OcReturnsVoid = false);
            AssertCpuOcRejected(facts, value => value.OcParameterIsRefString = false);
            AssertCpuOcRejected(facts, value => value.OcParameterIsOut = true);
        }

        private static void AssertCpuOcRejected(
            AorusControl.Hardware.CpuOcContractFacts source,
            Action<AorusControl.Hardware.CpuOcContractFacts> change)
        {
            var copy = source.Copy();
            change(copy);
            TestAssert.True(!AorusControl.Hardware.CpuProfileController.ValidateContractFacts(copy).AcceptedContract, "Every CPUOC contract fact must fail closed.");
        }

        private static void Task6ProfileMappingsAreExact()
        {
            AssertProfileMapping(
                AorusControl.SystemProfile.Creator,
                false,
                "six",
                AorusControl.PowerOverlayMode.Balanced,
                false);
            AssertProfileMapping(
                AorusControl.SystemProfile.Turbo,
                false,
                "six",
                AorusControl.PowerOverlayMode.Performance,
                true);
            AssertProfileMapping(
                AorusControl.SystemProfile.Gaming,
                true,
                "three",
                AorusControl.PowerOverlayMode.Balanced,
                true);
            AssertProfileMapping(
                AorusControl.SystemProfile.Gaming,
                false,
                "two",
                AorusControl.PowerOverlayMode.Balanced,
                false);
            AssertProfileMapping(
                AorusControl.SystemProfile.Meeting,
                false,
                "dc",
                AorusControl.PowerOverlayMode.Balanced,
                false);
            AssertProfileMapping(
                AorusControl.SystemProfile.QuietSaving,
                false,
                "dc",
                AorusControl.PowerOverlayMode.Saver,
                false);
        }

        private static void AssertProfileMapping(
            AorusControl.SystemProfile profile,
            bool dynamicBoost,
            string cpuTarget,
            AorusControl.PowerOverlayMode overlay,
            bool expectedDynamicBoost)
        {
            var definition = AorusControl.ProfileDefinition.For(profile, dynamicBoost);
            TestAssert.Equal(profile, definition.Profile);
            TestAssert.Equal(cpuTarget, definition.CpuTarget);
            TestAssert.Equal(overlay, definition.PowerOverlay);
            TestAssert.Equal(expectedDynamicBoost, definition.DynamicBoostEnabled);
        }

        private static void Task6ChargeAndDynamicBoostCallsAreTypedAndOrdered()
        {
            var calls = new List<RecordedFanWrite>();
            var wmi = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromSeconds(1),
                (method, arguments) =>
                {
                    calls.Add(new RecordedFanWrite(method, arguments));
                    return Task.FromResult(0);
                });

            wmi.ApplyChargeLimit(AorusControl.ChargeLimit.Full).GetAwaiter().GetResult();
            AssertChargeCall(calls, 0, "SetChargePolicy", 0);
            AssertChargeCall(calls, 1, "SetChargeStop", 100);
            calls.Clear();

            wmi.ApplyChargeLimit(AorusControl.ChargeLimit.Balanced).GetAwaiter().GetResult();
            AssertChargeCall(calls, 0, "SetChargePolicy", 4);
            AssertChargeCall(calls, 1, "SetChargeStop", 80);
            calls.Clear();

            wmi.ApplyChargeLimit(AorusControl.ChargeLimit.Lifespan).GetAwaiter().GetResult();
            AssertChargeCall(calls, 0, "SetChargePolicy", 4);
            AssertChargeCall(calls, 1, "SetChargeStop", 60);
            calls.Clear();

            wmi.SetDynamicBoostStatus(false).GetAwaiter().GetResult();
            wmi.SetDynamicBoostStatus(true).GetAwaiter().GetResult();
            TestAssert.Equal(2, calls.Count);
            TestAssert.Equal("SetDynamicBoostStatus", calls[0].Method);
            TestAssert.Equal(typeof(ushort), calls[0].Arguments["Data"].GetType());
            TestAssert.Equal((ushort)0, (ushort)calls[0].Arguments["Data"]);
            TestAssert.Equal("SetDynamicBoostStatus", calls[1].Method);
            TestAssert.Equal(typeof(ushort), calls[1].Arguments["Data"].GetType());
            TestAssert.Equal((ushort)1, (ushort)calls[1].Arguments["Data"]);

            TestAssert.Throws<ArgumentException>(() =>
                wmi.WriteAsync(
                    "_gpu",
                    new Dictionary<string, object> { { "Data", (ushort)1 } })
                    .GetAwaiter()
                    .GetResult());
            TestAssert.Equal(2, calls.Count);

            calls.Clear();
            var policyFailure = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromSeconds(1),
                (method, arguments) =>
                {
                    calls.Add(new RecordedFanWrite(method, arguments));
                    return Task.FromException(new InvalidOperationException("policy failed"));
                });
            TestAssert.Throws<InvalidOperationException>(() =>
                policyFailure.ApplyChargeLimit(AorusControl.ChargeLimit.Balanced).GetAwaiter().GetResult());
            TestAssert.Equal(1, calls.Count);
            TestAssert.Equal("SetChargePolicy", calls[0].Method);

            calls.Clear();
            var stopFailure = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromSeconds(1),
                (method, arguments) =>
                {
                    calls.Add(new RecordedFanWrite(method, arguments));
                    return method == "SetChargeStop"
                        ? Task.FromException(new InvalidOperationException("stop failed"))
                        : Task.CompletedTask;
                });
            TestAssert.Throws<InvalidOperationException>(() =>
                stopFailure.ApplyChargeLimit(AorusControl.ChargeLimit.Balanced).GetAwaiter().GetResult());
            TestAssert.Equal(2, calls.Count);
            TestAssert.Equal("SetChargePolicy", calls[0].Method);
            TestAssert.Equal("SetChargeStop", calls[1].Method);
        }

        private static void AssertChargeCall(List<RecordedFanWrite> calls, int index, string method, int data)
        {
            TestAssert.Equal(2, calls.Count);
            TestAssert.Equal(method, calls[index].Method);
            TestAssert.Equal(typeof(int), calls[index].Arguments["Data"].GetType());
            TestAssert.Equal(data, (int)calls[index].Arguments["Data"]);
        }

        private static void Task6ChargePolicyReadbackIsHonest()
        {
            AssertChargePolicyReadback(
                () => Task.FromResult<object>((uint)0),
                AorusControl.Hardware.ChargePolicyState.Full);
            AssertChargePolicyReadback(
                () => Task.FromResult<object>((uint)4),
                AorusControl.Hardware.ChargePolicyState.Limited);
            AssertChargePolicyReadback(
                () => Task.FromResult<object>(9),
                AorusControl.Hardware.ChargePolicyState.Unknown);
            AssertChargePolicyReadback(
                () => Task.FromResult<object>("4"),
                AorusControl.Hardware.ChargePolicyState.Unknown);
            AssertChargePolicyReadback(
                () => Task.FromException<object>(new InvalidOperationException("getter failed")),
                AorusControl.Hardware.ChargePolicyState.Unknown);

            var getter80 = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromSeconds(1),
                null,
                () => Task.FromResult<object>((uint)4));
            var getter60 = new AorusControl.Hardware.GigabyteWmi(
                TimeSpan.FromSeconds(1),
                null,
                () => Task.FromResult<object>((uint)4));
            TestAssert.Equal(
                getter80.GetChargePolicy().GetAwaiter().GetResult(),
                getter60.GetChargePolicy().GetAwaiter().GetResult());
            TestAssert.Equal(
                AorusControl.Hardware.ChargePolicyState.Limited,
                getter80.GetChargePolicy().GetAwaiter().GetResult());
        }

        private static void AssertChargePolicyReadback(
            Func<Task<object>> getter,
            AorusControl.Hardware.ChargePolicyState expected)
        {
            var wmi = new AorusControl.Hardware.GigabyteWmi(TimeSpan.FromSeconds(1), null, getter);
            TestAssert.Equal(expected, wmi.GetChargePolicy().GetAwaiter().GetResult());
        }

        private static void WindowsPowerPlanResolveCreatesMissingCopies()
        {
            TestAssert.Equal(
                "PowerSaver,Balanced,HighPerformance,UltimatePerformance",
                string.Join(",", Enum.GetNames(typeof(AorusControl.PowerPlanMode))));
            TestAssert.Equal(
                new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"),
                AorusControl.Hardware.PowerPlanController.BalancedId);
            TestAssert.Equal(
                new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
                AorusControl.Hardware.PowerPlanController.HighPerformanceId);
            TestAssert.Equal(
                new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61"),
                AorusControl.Hardware.PowerPlanController.UltimatePerformanceId);
            TestAssert.Equal(
                new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"),
                AorusControl.Hardware.PowerPlanController.PowerSaverId);

            var duplicated = new List<Guid>();
            var created = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var listed = new[]
            {
                new AorusControl.Hardware.PowerPlanInfo(
                    AorusControl.Hardware.PowerPlanController.BalancedId,
                    "Balanced")
            };
            var resolved = AorusControl.Hardware.PowerPlanController.ResolveOrCreate(
                AorusControl.PowerPlanMode.HighPerformance,
                listed,
                template =>
                {
                    duplicated.Add(template);
                    return created;
                });
            TestAssert.Equal(created, resolved);
            TestAssert.Equal(1, duplicated.Count);
            TestAssert.Equal(AorusControl.Hardware.PowerPlanController.HighPerformanceId, duplicated[0]);

            var existingHigh = new Guid("205f44f3-f0fa-4ad0-92eb-148fa3a17054");
            listed = new[]
            {
                new AorusControl.Hardware.PowerPlanInfo(
                    AorusControl.Hardware.PowerPlanController.BalancedId,
                    "Balanced"),
                new AorusControl.Hardware.PowerPlanInfo(existingHigh, "High performance")
            };
            duplicated.Clear();
            resolved = AorusControl.Hardware.PowerPlanController.ResolveOrCreate(
                AorusControl.PowerPlanMode.HighPerformance,
                listed,
                template =>
                {
                    duplicated.Add(template);
                    return created;
                });
            TestAssert.Equal(existingHigh, resolved);
            TestAssert.Equal(0, duplicated.Count);

            var existingUltimate = new Guid("ba2085c5-c62c-43b3-a947-e30583903b4b");
            listed = new[]
            {
                new AorusControl.Hardware.PowerPlanInfo(existingUltimate, "Максимальная производительность")
            };
            resolved = AorusControl.Hardware.PowerPlanController.ResolveOrCreate(
                AorusControl.PowerPlanMode.UltimatePerformance,
                listed,
                template =>
                {
                    throw new InvalidOperationException("Existing Ultimate must not be duplicated.");
                });
            TestAssert.Equal(existingUltimate, resolved);

            resolved = AorusControl.Hardware.PowerPlanController.ResolveOrCreate(
                AorusControl.PowerPlanMode.Balanced,
                new AorusControl.Hardware.PowerPlanInfo[0],
                template =>
                {
                    throw new InvalidOperationException("Balanced must not be duplicated.");
                });
            TestAssert.Equal(AorusControl.Hardware.PowerPlanController.BalancedId, resolved);

            var directory = NewTempDirectory();
            try
            {
                var store = new AorusControl.SettingsStore(directory);
                store.Save(AorusControl.AppSettings.CreateDefaults());
                var loaded = store.Load();
                TestAssert.Equal(false, loaded.Settings.PowerPlan.HasValue);

                var settings = AorusControl.AppSettings.CreateDefaults();
                settings.PowerPlan = AorusControl.PowerPlanMode.UltimatePerformance;
                store.Save(settings);
                loaded = store.Load();
                TestAssert.Equal(true, loaded.Settings.PowerPlan.HasValue);
                TestAssert.Equal(AorusControl.PowerPlanMode.UltimatePerformance, loaded.Settings.PowerPlan.Value);
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static void Task6PowerOverlayAbiAndGateAreExact()
        {
            var setter = typeof(AorusControl.Hardware.PowerOverlay).GetMethod("PowerSetActiveOverlayScheme", BindingFlags.NonPublic | BindingFlags.Static);
            var getter = typeof(AorusControl.Hardware.PowerOverlay).GetMethod("PowerGetActualOverlayScheme", BindingFlags.NonPublic | BindingFlags.Static);
            TestAssert.True(setter != null && setter.ReturnType == typeof(uint) && setter.GetParameters().Length == 1 &&
                setter.GetParameters()[0].ParameterType == typeof(Guid).MakeByRefType() && !setter.GetParameters()[0].IsOut,
                "Power setter ABI must be uint PowerSetActiveOverlayScheme(ref Guid).");
            TestAssert.True(getter != null && getter.ReturnType == typeof(uint) && getter.GetParameters().Length == 1 &&
                getter.GetParameters()[0].ParameterType == typeof(Guid).MakeByRefType() && getter.GetParameters()[0].IsOut,
                "Power getter ABI must be uint PowerGetActualOverlayScheme(out Guid).");
            TestAssert.Equal(
                new Guid("00000000-0000-0000-0000-000000000000"),
                AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Balanced));
            TestAssert.Equal(
                new Guid("ded574b5-45a0-4f42-8737-46345c09c238"),
                AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Performance));
            TestAssert.Equal(
                new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"),
                AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Saver));
            TestAssert.True(
                AorusControl.Hardware.PowerOverlay.IsReadBackMatch(
                    AorusControl.PowerOverlayMode.Balanced,
                    new Guid("00000000-0000-0000-0000-000000000000")),
                "Balanced overlay must accept the zero GUID read-back.");
            TestAssert.True(
                AorusControl.Hardware.PowerOverlay.IsReadBackMatch(
                    AorusControl.PowerOverlayMode.Balanced,
                    new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")),
                "Balanced overlay must accept the standard Windows read-back alias.");
            TestAssert.True(
                !AorusControl.Hardware.PowerOverlay.IsReadBackMatch(
                    AorusControl.PowerOverlayMode.Performance,
                    new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")),
                "A Balanced alias must not confirm Performance.");

            var setterCalls = 0;
            var started = new ManualResetEventSlim(false);
            var pending = new TaskCompletionSource<uint>();
            var overlay = new AorusControl.Hardware.PowerOverlay(
                TimeSpan.FromMilliseconds(25),
                guid =>
                {
                    setterCalls++;
                    started.Set();
                    return pending.Task;
                },
                () => Task.FromResult(Tuple.Create(
                    (uint)0,
                    AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Balanced))));

            var first = Task.Run(() => TryApplyOverlay(overlay, AorusControl.PowerOverlayMode.Performance));
            TestAssert.True(started.Wait(TimeSpan.FromSeconds(1)), "Overlay setter must start through the injected delegate.");
            var second = Task.Run(() => TryApplyOverlay(overlay, AorusControl.PowerOverlayMode.Saver));
            TestAssert.True(first.Wait(TimeSpan.FromSeconds(1)), "Overlay timeout must return before the underlying task is released.");
            TestAssert.True(!first.Result, "Overlay timeout must report an unknown/failed result.");
            TestAssert.True(!second.IsCompleted, "Overlay gate must remain owned until the underlying task completes.");
            TestAssert.Equal(1, setterCalls);
            pending.SetResult(0);
            TestAssert.True(second.Wait(TimeSpan.FromSeconds(1)), "A queued overlay call must complete after the first native task.");
            TestAssert.True(second.Result, "Queued overlay call must complete after native task release.");
            TestAssert.Equal(2, setterCalls);

            var failing = new AorusControl.Hardware.PowerOverlay(
                TimeSpan.FromSeconds(1),
                guid => Task.FromResult((uint)5),
                () => Task.FromResult(Tuple.Create(
                    (uint)0,
                    AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Balanced))));
            TestAssert.True(!TryApplyOverlay(failing, AorusControl.PowerOverlayMode.Balanced), "A non-zero powrprof return must not confirm the overlay.");
            TestAssert.True(overlay.Confirm(AorusControl.PowerOverlayMode.Balanced), "Caller-owned Guid read-back must confirm without allocation/free ownership.");

            var getterFailure = new AorusControl.Hardware.PowerOverlay(
                TimeSpan.FromSeconds(1),
                guid => Task.FromResult((uint)0),
                () => Task.FromResult(Tuple.Create(
                    (uint)5,
                    AorusControl.Hardware.PowerOverlay.GuidFor(AorusControl.PowerOverlayMode.Balanced))));
            TestAssert.True(!getterFailure.Confirm(AorusControl.PowerOverlayMode.Balanced), "A non-zero read-back return must not confirm an overlay.");
        }

        private static bool TryApplyOverlay(
            AorusControl.Hardware.PowerOverlay overlay,
            AorusControl.PowerOverlayMode mode)
        {
            try
            {
                return overlay.Apply(mode);
            }
            catch
            {
                return false;
            }
        }

        private static void Task6CpuApplyIsClosedAndSerialized()
        {
            var approved = AorusControl.Hardware.CpuOcContractFacts.Approved();
            var targets = new[] { "dc", "two", "three", "six" };
            foreach (var target in targets)
            {
                var received = (string)null;
                var invocationCount = 0;
                var order = new List<string>();
                var applied = TryApplyCpu(
                    target,
                    () =>
                    {
                        order.Add("probe");
                        return approved.Copy();
                    },
                    () =>
                    {
                        order.Add("load");
                        return new object();
                    },
                    (instance, arguments) =>
                    {
                        order.Add("invoke");
                        invocationCount++;
                        TestAssert.Equal(1, arguments.Length);
                        received = arguments[0] as string;
                        return Task.FromResult(0);
                    },
                    TimeSpan.FromSeconds(1));
                TestAssert.True(applied, "Approved CPUOC target must apply through the injected runtime seam.");
                TestAssert.Equal(target, received);
                TestAssert.Equal(1, invocationCount);
                AssertSequence(new[] { "probe", "load", "invoke" }, order);
            }

            var loaderCalls = 0;
            var invocationCalls = 0;
            var changedHashOrder = new List<string>();
            TestAssert.True(
                !TryApplyCpu(
                    "raw-target",
                    () => approved.Copy(),
                    () =>
                    {
                        loaderCalls++;
                        return new object();
                    },
                    (instance, arguments) =>
                    {
                        invocationCalls++;
                        return Task.FromResult(0);
                    },
                    TimeSpan.FromSeconds(1)),
                "CPUOC must reject targets outside the closed allowlist.");
            TestAssert.Equal(0, loaderCalls);
            TestAssert.Equal(0, invocationCalls);

            var changedHash = approved.Copy();
            changedHash.Sha256 = "00";
            TestAssert.True(
                !TryApplyCpu(
                    "two",
                    () =>
                    {
                        changedHashOrder.Add("probe");
                        return changedHash;
                    },
                    () =>
                    {
                        loaderCalls++;
                        return new object();
                    },
                    (instance, arguments) =>
                    {
                        invocationCalls++;
                        return Task.FromResult(0);
                    },
                    TimeSpan.FromSeconds(1)),
                "A changed CPUOC hash must fail closed immediately before loading or invoking.");
            TestAssert.Equal(0, loaderCalls);
            TestAssert.Equal(0, invocationCalls);
            AssertSequence(new[] { "probe" }, changedHashOrder);

            var started = new ManualResetEventSlim(false);
            var pending = new TaskCompletionSource<int>();
            var timeoutInvocations = 0;
            var timeoutController = new Func<string, bool>(target => TryApplyCpu(
                target,
                () => approved.Copy(),
                () => new object(),
                (instance, arguments) =>
                {
                    timeoutInvocations++;
                    started.Set();
                    return pending.Task;
                },
                TimeSpan.FromMilliseconds(25)));

            var first = Task.Run(() => timeoutController("two"));
            TestAssert.True(started.Wait(TimeSpan.FromSeconds(1)), "CPUOC invocation must start through the injected seam.");
            var second = Task.Run(() => timeoutController("three"));
            TestAssert.True(first.Wait(TimeSpan.FromSeconds(1)), "CPUOC timeout must return before the underlying task is released.");
            TestAssert.True(!first.Result, "CPUOC timeout must report an unknown/failed result.");
            TestAssert.True(!second.IsCompleted, "CPUOC gate must remain owned until the underlying task completes.");
            TestAssert.Equal(1, timeoutInvocations);
            pending.SetResult(0);
            TestAssert.True(second.Wait(TimeSpan.FromSeconds(1)), "A queued CPUOC target must complete after the first native task.");
            TestAssert.True(second.Result, "Queued CPUOC target must complete after native task release.");
            TestAssert.Equal(2, timeoutInvocations);
        }

        private static bool TryApplyCpu(
            string target,
            Func<AorusControl.Hardware.CpuOcContractFacts> probe,
            Func<object> loader,
            Func<object, object[], Task> invoke,
            TimeSpan deadline)
        {
            try
            {
                return AorusControl.Hardware.CpuProfileController.Apply(target, probe, loader, invoke, deadline);
            }
            catch
            {
                return false;
            }
        }

        private static void Task6CanaryNamesSequencesAndSafetyAreClosed()
        {
            AssertCanaryName("overlay-cycle", AorusControl.CanaryScenario.OverlayCycle);
            AssertCanaryName("dynamic-boost-cycle", AorusControl.CanaryScenario.DynamicBoostCycle);
            AssertCanaryName("charge-100-cycle", AorusControl.CanaryScenario.Charge100Cycle);
            AssertCanaryName("charge-80-cycle", AorusControl.CanaryScenario.Charge80Cycle);
            AssertCanaryName("charge-60-cycle", AorusControl.CanaryScenario.Charge60Cycle);
            AssertCanaryName("cpu-dc-cycle", AorusControl.CanaryScenario.CpuDcCycle);
            AssertCanaryName("cpu-two-cycle", AorusControl.CanaryScenario.CpuTwoCycle);
            AssertCanaryName("cpu-three-cycle", AorusControl.CanaryScenario.CpuThreeCycle);
            AssertCanaryName("cpu-six-cycle", AorusControl.CanaryScenario.CpuSixCycle);

            AorusControl.CanaryScenario parsed;
            TestAssert.True(AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "overlay-cycle", "--acknowledge-hardware-write" },
                out parsed), "The exact overlay canary shape must parse.");
            TestAssert.Equal(AorusControl.CanaryScenario.OverlayCycle, parsed);
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "overlay-cycle", "--acknowledge-hardware-write", "Performance" },
                out parsed), "Raw overlay values must not come from CLI arguments.");
            TestAssert.True(!AorusControl.CanaryRunner.TryParseArguments(
                new[] { "--canary", "cpu-two-cycle" },
                out parsed), "Hardware canaries require the acknowledge flag.");
            TestAssert.True(!AorusControl.CanaryRunner.TryParseName("cpu-two-cycle-with-target-two", out parsed), "Raw CPU targets must not be encoded in canary names.");

            var overlayModes = new List<AorusControl.PowerOverlayMode>();
            var overlayReads = new List<AorusControl.PowerOverlayMode>();
            var dependencies = Task6CanaryDependencies(
                () => true,
                mode =>
                {
                    overlayModes.Add(mode);
                    return true;
                },
                mode =>
                {
                    overlayReads.Add(mode);
                    return true;
                },
                enabled =>
                {
                    DynamicBoostCalls.Add(enabled);
                    return true;
                },
                limit =>
                {
                    ChargeCalls.Add(limit);
                    return true;
                },
                target =>
                {
                    CpuCalls.Add(target);
                    return true;
                });
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, dependencies));
            AssertSequence(
                new[]
                {
                    AorusControl.PowerOverlayMode.Balanced,
                    AorusControl.PowerOverlayMode.Performance,
                    AorusControl.PowerOverlayMode.Balanced,
                    AorusControl.PowerOverlayMode.Saver,
                    AorusControl.PowerOverlayMode.Balanced
                },
                overlayModes);
            AssertSequence(overlayModes, overlayReads);

            DynamicBoostCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, dependencies));
            AssertSequence(new[] { false, true, false }, DynamicBoostCalls);

            ChargeCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge100Cycle, dependencies));
            AssertSequence(new[] { AorusControl.ChargeLimit.Full }, ChargeCalls);
            ChargeCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, dependencies));
            AssertSequence(new[] { AorusControl.ChargeLimit.Balanced, AorusControl.ChargeLimit.Full }, ChargeCalls);
            ChargeCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge60Cycle, dependencies));
            AssertSequence(new[] { AorusControl.ChargeLimit.Lifespan, AorusControl.ChargeLimit.Full }, ChargeCalls);

            CpuCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuDcCycle, dependencies));
            AssertSequence(new[] { "dc" }, CpuCalls);
            CpuCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuTwoCycle, dependencies));
            AssertSequence(new[] { "two", "dc" }, CpuCalls);
            CpuCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuThreeCycle, dependencies));
            AssertSequence(new[] { "three", "dc" }, CpuCalls);
            CpuCalls.Clear();
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuSixCycle, dependencies));
            AssertSequence(new[] { "six", "dc" }, CpuCalls);

            overlayModes.Clear();
            overlayReads.Clear();
            var failedOverlay = Task6CanaryDependencies(
                () => true,
                mode =>
                {
                    overlayModes.Add(mode);
                    return mode != AorusControl.PowerOverlayMode.Performance;
                },
                mode =>
                {
                    overlayReads.Add(mode);
                    return true;
                },
                enabled => true,
                limit => true,
                target => true);
            var failedOverlayLogs = new List<string>();
            failedOverlay.WriteLog = (operation, detail, duration, errorCode) =>
            {
                failedOverlayLogs.Add(detail);
                return null;
            };
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, failedOverlay));
            AssertSequence(
                new[]
                {
                    AorusControl.PowerOverlayMode.Balanced,
                    AorusControl.PowerOverlayMode.Performance,
                    AorusControl.PowerOverlayMode.Balanced
                },
                overlayModes);
            TestAssert.Equal(2, overlayReads.Count);
            AssertUnknownWithConfirmedSafeReturn(failedOverlayLogs);

            var failedDynamic = new List<bool>();
            var dynamicFailure = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled =>
                {
                    failedDynamic.Add(enabled);
                    return !enabled;
                },
                limit => true,
                target => true);
            var dynamicFailureLogs = new List<string>();
            dynamicFailure.WriteLog = (operation, detail, duration, errorCode) =>
            {
                dynamicFailureLogs.Add(detail);
                return null;
            };
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, dynamicFailure));
            AssertSequence(new[] { false, true, false }, failedDynamic);
            AssertUnknownWithConfirmedSafeReturn(dynamicFailureLogs);

            var overlayAfterLogFailure = new List<AorusControl.PowerOverlayMode>();
            var overlayLogFailure = Task6CanaryDependencies(
                () => true,
                mode =>
                {
                    overlayAfterLogFailure.Add(mode);
                    return true;
                },
                mode => true,
                enabled => true,
                limit => true,
                target => true);
            overlayLogFailure.WriteLog = (operation, detail, duration, errorCode) =>
                operation == "task6-step" && detail.Contains("mode=Performance") ? "log failed" : null;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, overlayLogFailure));
            AssertSequence(
                new[]
                {
                    AorusControl.PowerOverlayMode.Balanced,
                    AorusControl.PowerOverlayMode.Performance,
                    AorusControl.PowerOverlayMode.Balanced
                },
                overlayAfterLogFailure);

            var dynamicAfterLogFailure = new List<bool>();
            var dynamicLogFailure = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled =>
                {
                    dynamicAfterLogFailure.Add(enabled);
                    return true;
                },
                limit => true,
                target => true);
            dynamicLogFailure.WriteLog = (operation, detail, duration, errorCode) =>
                operation == "task6-step" && detail.Contains("enabled=True") ? "log failed" : null;
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, dynamicLogFailure));
            AssertSequence(new[] { false, true, false }, dynamicAfterLogFailure);

            var blockedCalls = 0;
            var blocked = Task6CanaryDependencies(
                () => false,
                mode =>
                {
                    blockedCalls++;
                    return true;
                },
                mode =>
                {
                    blockedCalls++;
                    return true;
                },
                enabled =>
                {
                    blockedCalls++;
                    return true;
                },
                limit =>
                {
                    blockedCalls++;
                    return true;
                },
                target =>
                {
                    blockedCalls++;
                    return true;
                });
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, blocked));
            TestAssert.Equal(0, blockedCalls);
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, blocked));
            TestAssert.Equal(0, blockedCalls);
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuTwoCycle, blocked));
            TestAssert.Equal(0, blockedCalls);
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, blocked));
            TestAssert.Equal(2, blockedCalls);

            var freshDiscoveryCalls = 0;
            var freshSnapshot = SupportedTask6Discovery();
            var freshDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit => true,
                target => true);
            freshDependencies.Discover = () =>
            {
                freshDiscoveryCalls++;
                return freshSnapshot;
            };
            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, freshDependencies));
            TestAssert.True(freshDiscoveryCalls >= 5, "Overlay must repeat discovery before every target step.");

            var blockedByModelCalls = 0;
            var unsupportedModel = SupportedTask6Discovery();
            unsupportedModel.Model = "Other model";
            var unsupportedModelDependencies = Task6CanaryDependencies(
                () => true,
                mode =>
                {
                    blockedByModelCalls++;
                    return true;
                },
                mode => true,
                enabled => true,
                limit => true,
                target => true);
            unsupportedModelDependencies.Discover = () => unsupportedModel;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, unsupportedModelDependencies));
            TestAssert.Equal(0, blockedByModelCalls);

            var conflict = SupportedTask6Discovery();
            conflict.Processes = AorusControl.Hardware.ProcessProbeState.Unknown;
            var conflictCalls = 0;
            var conflictDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled =>
                {
                    conflictCalls++;
                    return true;
                },
                limit => true,
                target => true);
            conflictDependencies.Discover = () => conflict;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, conflictDependencies));
            TestAssert.Equal(0, conflictCalls);

            var missingDynamic = SupportedTask6Discovery();
            missingDynamic.WmiSetMethods.Remove("SetDynamicBoostStatus");
            var missingDynamicCalls = 0;
            var missingDynamicDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled =>
                {
                    missingDynamicCalls++;
                    return true;
                },
                limit => true,
                target => true);
            missingDynamicDependencies.Discover = () => missingDynamic;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, missingDynamicDependencies));
            TestAssert.Equal(0, missingDynamicCalls);

            var missingCharge = SupportedTask6Discovery();
            missingCharge.WmiSetMethods.Remove("SetChargeStop");
            var missingChargeCalls = 0;
            var missingChargeDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit =>
                {
                    missingChargeCalls++;
                    return true;
                },
                target => true);
            missingChargeDependencies.Discover = () => missingCharge;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, missingChargeDependencies));
            TestAssert.Equal(0, missingChargeCalls);

            var missingChargeGetter = SupportedTask6Discovery();
            missingChargeGetter.WmiGetMethods.Clear();
            missingChargeCalls = 0;
            var missingChargeGetterDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit =>
                {
                    missingChargeCalls++;
                    return true;
                },
                target => true);
            missingChargeGetterDependencies.Discover = () => missingChargeGetter;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, missingChargeGetterDependencies));
            TestAssert.Equal(0, missingChargeCalls);

            var unknownChargeReads = 0;
            var unknownChargeCalls = new List<AorusControl.ChargeLimit>();
            var unknownChargeDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit =>
                {
                    unknownChargeCalls.Add(limit);
                    return true;
                },
                target => true,
                () =>
                {
                    unknownChargeReads++;
                    return AorusControl.Hardware.ChargePolicyState.Unknown;
                });
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, unknownChargeDependencies));
            AssertSequence(
                new[] { AorusControl.ChargeLimit.Balanced, AorusControl.ChargeLimit.Full },
                unknownChargeCalls);
            TestAssert.Equal(2, unknownChargeReads);

            var missingCpu = SupportedTask6Discovery();
            missingCpu.CpuOc = AorusControl.Hardware.CpuOcProbeResult.Unsupported("hash changed");
            var missingCpuCalls = 0;
            var missingCpuDependencies = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit => true,
                target =>
                {
                    missingCpuCalls++;
                    return true;
                });
            missingCpuDependencies.Discover = () => missingCpu;
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuTwoCycle, missingCpuDependencies));
            TestAssert.Equal(0, missingCpuCalls);

            var nullSafeCalls = 0;
            var nullSafeDependencies = Task6CanaryDependencies(
                null,
                mode =>
                {
                    nullSafeCalls++;
                    return true;
                },
                mode => true,
                enabled =>
                {
                    nullSafeCalls++;
                    return true;
                },
                limit => true,
                target =>
                {
                    nullSafeCalls++;
                    return true;
                });
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.OverlayCycle, nullSafeDependencies));
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, nullSafeDependencies));
            TestAssert.Equal(3, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuTwoCycle, nullSafeDependencies));
            TestAssert.Equal(0, nullSafeCalls);

            var failedCharge = new List<AorusControl.ChargeLimit>();
            var chargeFailure = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit =>
                {
                    failedCharge.Add(limit);
                    return limit != AorusControl.ChargeLimit.Balanced;
                },
                target => true);
            var chargeFailureLogs = new List<string>();
            chargeFailure.WriteLog = (operation, detail, duration, errorCode) =>
            {
                chargeFailureLogs.Add(detail);
                return null;
            };
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.Charge80Cycle, chargeFailure));
            AssertSequence(
                new[] { AorusControl.ChargeLimit.Balanced, AorusControl.ChargeLimit.Full },
                failedCharge);
            AssertUnknownWithConfirmedSafeReturn(chargeFailureLogs);

            var failedCpu = new List<string>();
            var cpuFailure = Task6CanaryDependencies(
                () => true,
                mode => true,
                mode => true,
                enabled => true,
                limit => true,
                target =>
                {
                    failedCpu.Add(target);
                    return target != "two";
                });
            var cpuFailureLogs = new List<string>();
            cpuFailure.WriteLog = (operation, detail, duration, errorCode) =>
            {
                cpuFailureLogs.Add(detail);
                return null;
            };
            TestAssert.Equal(1, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.CpuTwoCycle, cpuFailure));
            AssertSequence(new[] { "two", "dc" }, failedCpu);
            AssertUnknownWithConfirmedSafeReturn(cpuFailureLogs);
            TestAssert.Equal(2, AorusControl.CanaryRunner.Run((AorusControl.CanaryScenario)99, dependencies));
        }

        private static void AssertUnknownWithConfirmedSafeReturn(IEnumerable<string> details)
        {
            TestAssert.True(
                details.Any(detail => detail.Contains("status=Unknown") && detail.Contains("safeReturn=Confirmed")),
                "Task 6 failures must log Unknown and the separately confirmed safe return.");
        }

        private static void AssertCanaryName(string name, AorusControl.CanaryScenario expected)
        {
            AorusControl.CanaryScenario parsed;
            TestAssert.True(AorusControl.CanaryRunner.TryParseName(name, out parsed), name + " must be allowlisted.");
            TestAssert.Equal(expected, parsed);
            TestAssert.Equal(name, AorusControl.CanaryRunner.Name(expected));
        }

        private static readonly List<bool> DynamicBoostCalls = new List<bool>();
        private static readonly List<AorusControl.ChargeLimit> ChargeCalls = new List<AorusControl.ChargeLimit>();
        private static readonly List<string> CpuCalls = new List<string>();

        private static void DynamicBoostCycleAppliesNormalWhenFanStateUnknown()
        {
            var fanModes = new List<AorusControl.FanMode>();
            DynamicBoostCalls.Clear();
            var dependencies = Task6CanaryDependencies(
                () => false,
                mode => true,
                mode => true,
                enabled =>
                {
                    DynamicBoostCalls.Add(enabled);
                    return true;
                },
                limit => true,
                target => true);
            dependencies.ApplyFan = (mode, snapshot) =>
            {
                fanModes.Add(mode);
                return new AorusControl.FanApplyResult(true, true, 3, null);
            };

            TestAssert.Equal(0, AorusControl.CanaryRunner.Run(AorusControl.CanaryScenario.DynamicBoostCycle, dependencies));
            TestAssert.Equal(1, fanModes.Count);
            TestAssert.Equal(AorusControl.FanMode.Normal, fanModes[0]);
            AssertSequence(new[] { false, true, false }, DynamicBoostCalls);
        }

        private static AorusControl.CanaryRunner.Dependencies Task6CanaryDependencies(
            Func<bool> hasConfirmedSafeFanState,
            Func<AorusControl.PowerOverlayMode, bool> applyOverlay,
            Func<AorusControl.PowerOverlayMode, bool> confirmOverlay,
            Func<bool, bool> applyDynamicBoost,
            Func<AorusControl.ChargeLimit, bool> applyCharge,
            Func<string, bool> applyCpu,
            Func<AorusControl.Hardware.ChargePolicyState> readChargePolicy = null)
        {
            AorusControl.ChargeLimit? appliedCharge = null;
            return new AorusControl.CanaryRunner.Dependencies
            {
                Discover = SupportedTask6Discovery,
                WriteLog = (operation, detail, duration, errorCode) => null,
                Output = value => { },
                HasConfirmedSafeFanState = hasConfirmedSafeFanState,
                ApplyOverlay = applyOverlay,
                ConfirmOverlay = confirmOverlay,
                ApplyDynamicBoost = applyDynamicBoost,
                ApplyCharge = limit =>
                {
                    var succeeded = applyCharge(limit);
                    if (succeeded)
                    {
                        appliedCharge = limit;
                    }

                    return succeeded;
                },
                ReadChargePolicy = readChargePolicy ?? (() =>
                    !appliedCharge.HasValue ? AorusControl.Hardware.ChargePolicyState.Unknown :
                    (appliedCharge.Value == AorusControl.ChargeLimit.Full
                        ? AorusControl.Hardware.ChargePolicyState.Full
                        : AorusControl.Hardware.ChargePolicyState.Limited)),
                ApplyCpu = applyCpu
            };
        }

        private static AorusControl.Hardware.DiscoverySnapshot SupportedTask6Discovery()
        {
            var snapshot = SupportedDiscovery();
            snapshot.WmiGetMethods = new HashSet<string>(new[] { "GetChargePolicy" }, StringComparer.Ordinal);
            return snapshot;
        }

        private static void AssertSequence<T>(IEnumerable<T> expected, IEnumerable<T> actual)
        {
            TestAssert.True(expected.SequenceEqual(actual), "Sequences differ.");
        }

        private static void Task6ProgramCannotDispatchInvalidOrDiagnosticCommands()
        {
            TestAssert.Equal(
                AorusControl.ProgramMode.Canary,
                AorusControl.Program.ParseArguments(new[] { "--canary", "cpu-two-cycle", "--acknowledge-hardware-write" }));
            TestAssert.Equal(
                AorusControl.ProgramMode.Invalid,
                AorusControl.Program.ParseArguments(new[] { "--canary", "cpu-two-cycle" }));

            var diagnostics = 0;
            var normal = 0;
            var canaries = 0;
            var output = 0;
            var logs = 0;
            var diagnoseExit = AorusControl.Program.Run(
                new[] { "--diagnose" },
                () =>
                {
                    diagnostics++;
                    return SupportedTask6Discovery();
                },
                () => normal++,
                value => output++,
                (operation, detail, duration, errorCode) =>
                {
                    logs++;
                    return null;
                },
                scenario =>
                {
                    canaries++;
                    return 0;
                });
            TestAssert.Equal(0, diagnoseExit);
            TestAssert.Equal(1, diagnostics);
            TestAssert.Equal(0, normal);
            TestAssert.Equal(0, canaries);
            TestAssert.True(output > 0 && logs == 1, "Diagnose must report and log without dispatching a canary.");

            var invalidExit = AorusControl.Program.Run(
                new[] { "--canary", "cpu-two-cycle" },
                () =>
                {
                    diagnostics++;
                    return SupportedTask6Discovery();
                },
                () => normal++,
                value => output++,
                (operation, detail, duration, errorCode) =>
                {
                    logs++;
                    return null;
                },
                scenario =>
                {
                    canaries++;
                    return 0;
                });
            TestAssert.Equal(2, invalidExit);
            TestAssert.Equal(0, canaries);
            TestAssert.Equal(1, diagnostics);
            TestAssert.Equal(0, normal);
        }

        private static void AppLogIsBoundedAndNonFatal()
        {
            var directory = NewTempDirectory();
            try
            {
                var log = new AorusControl.AppLog(directory, 1);
                string error;
                TestAssert.True(log.TryWrite("diagnose", "WMI metadata", TimeSpan.Zero, null, out error), error);
                TestAssert.True(log.TryWrite("diagnose", "HID 0414:7A3F length=9", TimeSpan.Zero, null, out error), error);
                TestAssert.True(File.Exists(Path.Combine(directory, "aorus-control.log")), "Current log must exist.");
                TestAssert.True(File.Exists(Path.Combine(directory, "aorus-control.previous.log")), "Rotation must retain exactly one previous log.");
                TestAssert.Equal(2, Directory.GetFiles(directory).Length);

                var filePath = Path.Combine(directory, "not-a-directory");
                File.WriteAllText(filePath, "file");
                var failingLog = new AorusControl.AppLog(filePath, 1);
                TestAssert.True(!failingLog.TryWrite("diagnose", "metadata", TimeSpan.Zero, null, out error), "Log I/O failures must be reported without throwing.");
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static AorusControl.Hardware.DiscoverySnapshot SupportedDiscovery()
        {
            return new AorusControl.Hardware.DiscoverySnapshot
            {
                Model = "AORUS 15X ASF",
                WmiSetClassAvailable = true,
                WmiSetInstanceAvailable = true,
                WmiGetClassAvailable = true,
                WmiGetInstanceAvailable = true,
                WmiSetMethods = new System.Collections.Generic.HashSet<string>(new[]
                {
                    "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetNvThermalTarget", "SetFixedFanSpeed", "SetGPUFanDuty", "SetFanIndexValue",
                    "SetChargePolicy", "SetChargeStop", "SetDynamicBoostStatus"
                }, StringComparer.Ordinal),
                CpuOc = AorusControl.Hardware.CpuOcProbeResult.Accepted(),
                Processes = AorusControl.Hardware.ProcessProbeState.Clear,
                KeyboardCandidates = new System.Collections.Generic.List<AorusControl.Hardware.HidCandidate>(),
                RearCandidates = new System.Collections.Generic.List<AorusControl.Hardware.HidCandidate>(),
                KeyboardEnumerationComplete = true,
                RearEnumerationComplete = true
            };
        }

        private static AorusControl.Hardware.DiscoverySnapshot SupportedLightingDiscovery(
            AorusControl.Hardware.HidCandidate keyboard,
            AorusControl.Hardware.HidCandidate rear)
        {
            var snapshot = SupportedDiscovery();
            if (keyboard != null)
            {
                snapshot.KeyboardCandidates.Add(keyboard);
            }

            if (rear != null)
            {
                snapshot.RearCandidates.Add(rear);
            }

            return snapshot;
        }

        private static AorusControl.Hardware.DiscoverySnapshot LightingDiscovery(
            AorusControl.Hardware.HidCandidate keyboard,
            AorusControl.Hardware.HidCandidate rear)
        {
            return SupportedLightingDiscovery(keyboard, rear);
        }

        private static byte[] ValidFanBytes()
        {
            var bytes = new byte[30];
            for (var index = 0; index < 15; index++)
            {
                bytes[index * 2] = (byte)(index + 1);
                bytes[index * 2 + 1] = (byte)(index * 4);
            }

            return bytes;
        }

        private static string NewTempDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "AorusControl.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void DeleteTempDirectory(string directory)
        {
            for (int retry = 0; Directory.Exists(directory); retry++)
            {
                try { Directory.Delete(directory, true); }
                catch (IOException) when (retry < 4) { System.Threading.Thread.Sleep(50); }
            }
        }
    }
}
