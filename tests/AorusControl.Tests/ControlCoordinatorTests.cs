using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AorusControl.Hardware;

namespace AorusControl.Tests
{
    internal static class ControlCoordinatorTests
    {
        internal static void RunAll()
        {
            RunAllAsync().GetAwaiter().GetResult();
        }

        private static async Task RunAllAsync()
        {
            await Run("OnlyOneHardwareOperationRunsAtOnce", OnlyOneHardwareOperationRunsAtOnce).ConfigureAwait(false);
            await Run("PendingBlockIntentUsesNewestValue", PendingBlockIntentUsesNewestValue).ConfigureAwait(false);
            await Run("OverlayStateChangesFromDesiredToApplyingToConfirmed", OverlayStateChangesFromDesiredToApplyingToConfirmed).ConfigureAwait(false);
            await Run("PowerPlanSelectionPersistsAfterConfirm", PowerPlanSelectionPersistsAfterConfirm).ConfigureAwait(false);
            await Run("PreWriteFailurePreservesConfirmedStateAndDoesNotSave", PreWriteFailurePreservesConfirmedStateAndDoesNotSave).ConfigureAwait(false);
            await Run("PostWriteFailureMarksPartialAndDoesNotSave", PostWriteFailureMarksPartialAndDoesNotSave).ConfigureAwait(false);
            await Run("SaveFailureAfterHardwareSuccessDoesNotConfirm", SaveFailureAfterHardwareSuccessDoesNotConfirm).ConfigureAwait(false);
            await Run("DeadlineMarksUnknownBeforeUnderlyingCallDrains", DeadlineMarksUnknownBeforeUnderlyingCallDrains).ConfigureAwait(false);
            await Run("TimedOutCallPreventsLaterHardwareOverlap", TimedOutCallPreventsLaterHardwareOverlap).ConfigureAwait(false);
            await Run("ProfileWritesOverlayThenDynamicBoostThenCpu", ProfileWritesOverlayThenDynamicBoostThenCpu).ConfigureAwait(false);
            await Run("GamingProfileUsesDefaultDynamicBoostOnDespiteSavedManualOff", GamingProfileUsesDefaultDynamicBoostOnDespiteSavedManualOff).ConfigureAwait(false);
            await Run("FailedProfileCpuDoesNotConfirmOrPersistProfile", FailedProfileCpuDoesNotConfirmOrPersistProfile).ConfigureAwait(false);
            await Run("RestoreAppliesEverydayBlocksWhenOverlayUnavailable", RestoreAppliesEverydayBlocksWhenOverlayUnavailable).ConfigureAwait(false);
            await Run("RestoreDynamicFailureSkipsCpuButAppliesIndependentBlocks", RestoreDynamicFailureSkipsCpuButAppliesIndependentBlocks).ConfigureAwait(false);
            await Run("RestoreDoesNotApplyCpuProfiles", RestoreDoesNotApplyCpuProfiles).ConfigureAwait(false);
            await Run("ProfileSaveFailureCannotBeMaskedByLaterIndependentSaves", ProfileSaveFailureCannotBeMaskedByLaterIndependentSaves).ConfigureAwait(false);
            await Run("ManualOverlayAndDynamicBoostIntentSurviveProfileDefaults", ManualOverlayAndDynamicBoostIntentSurviveProfileDefaults).ConfigureAwait(false);
            await Run("NewerPendingIntentRemainsApplyingAfterOlderCompletion", NewerPendingIntentRemainsApplyingAfterOlderCompletion).ConfigureAwait(false);
            await Run("RestoreFanFailureUsesNormalThenAppliesIndependentBlocks", RestoreFanFailureUsesNormalThenAppliesIndependentBlocks).ConfigureAwait(false);
            await Run("RestoreClearsKeyboardIdleDimmed", RestoreClearsKeyboardIdleDimmed).ConfigureAwait(false);
            await Run("SuccessfulNormalFailsafeKeepsTargetDesired", SuccessfulNormalFailsafeKeepsTargetDesired).ConfigureAwait(false);
            await Run("FailsafeWriteFailureIsPartialAndReportsFailsafeError", FailsafeWriteFailureIsPartialAndReportsFailsafeError).ConfigureAwait(false);
            await Run("SaveFailureRollsBackFanAndLightingSettings", SaveFailureRollsBackFanAndLightingSettings).ConfigureAwait(false);
            await Run("UnknownFansBlockUnsafeOperationsOnly", UnknownFansBlockUnsafeOperationsOnly).ConfigureAwait(false);
            await Run("DynamicBoostOnAppliesSavedFanWhenUnconfirmed", DynamicBoostOnAppliesSavedFanWhenUnconfirmed).ConfigureAwait(false);
            await Run("GamingDynamicBoostDoesNotCallCpu", GamingDynamicBoostDoesNotCallCpu).ConfigureAwait(false);
            await Run("LightingFailureDoesNotRollbackConfirmedCharge", LightingFailureDoesNotRollbackConfirmedCharge).ConfigureAwait(false);
            await Run("PreWriteLightingFailureExposesNoWriteForUiRollback", PreWriteLightingFailureExposesNoWriteForUiRollback).ConfigureAwait(false);
            await Run("RestoreUsesSavedOrderAndSkipsUnavailableIdleOff", RestoreUsesSavedOrderAndSkipsUnavailableIdleOff).ConfigureAwait(false);
            await Run("DryRunDispatchIsClosedAndReadOnly", DryRunDispatchIsClosedAndReadOnly).ConfigureAwait(false);
            await Run("DryRunCoordinatorRecordsWithoutHardware", DryRunCoordinatorRecordsWithoutHardware).ConfigureAwait(false);
            await Run("LifecyclePolicyIsBounded", LifecyclePolicyIsBounded).ConfigureAwait(false);
            await Run("SecondInstanceSignalsWithoutStartingController", SecondInstanceSignalsWithoutStartingController).ConfigureAwait(false);
            await Run("WriteCommandsRequireExclusiveApplicationInstance", WriteCommandsRequireExclusiveApplicationInstance).ConfigureAwait(false);
            await Run("UiCapabilitiesFollowPhysicalEvidence", UiCapabilitiesFollowPhysicalEvidence).ConfigureAwait(false);
            await Run("ChoiceButtonsMarkDesiredOrConfirmedMode", ChoiceButtonsMarkDesiredOrConfirmedMode).ConfigureAwait(false);
            await Run("CoordinatorSeedsDesiredFromSavedSettings", CoordinatorSeedsDesiredFromSavedSettings).ConfigureAwait(false);
            await Run("CombinedStatusRequiresEveryBlockConfirmed", CombinedStatusRequiresEveryBlockConfirmed).ConfigureAwait(false);
            await Run("WindowCloseAndGccAutostartPoliciesAreExact", WindowCloseAndGccAutostartPoliciesAreExact).ConfigureAwait(false);
            await Run("ElevatedAutostartUsesHighestPrivilegesLogonTask", ElevatedAutostartUsesHighestPrivilegesLogonTask).ConfigureAwait(false);
            await Run("AutostartHidesWindowAndMinimizesThrottleStop", AutostartHidesWindowAndMinimizesThrottleStop).ConfigureAwait(false);
            await Run("ThrottleStopStartsOnceOnlyWhenCheckedAndIdle", ThrottleStopStartsOnceOnlyWhenCheckedAndIdle).ConfigureAwait(false);
            await Run("TelemetryDecodeAndFormatMatchLiveContract", TelemetryDecodeAndFormatMatchLiveContract).ConfigureAwait(false);
            await Run("BrightnessStepsAreTenPercent", BrightnessStepsAreTenPercent).ConfigureAwait(false);
            await Run("KeyboardIdlePolicyMatchesLastInput", KeyboardIdlePolicyMatchesLastInput).ConfigureAwait(false);
            await Run("IdleDimDoesNotPersistKeyboardOff", IdleDimDoesNotPersistKeyboardOff).ConfigureAwait(false);
            await Run("DuplicateIdleApplyJoinsPendingInsteadOfFailing", DuplicateIdleApplyJoinsPendingInsteadOfFailing).ConfigureAwait(false);
            await Run("DryRunFooterControlsFitInsideClientArea", DryRunFooterControlsFitInsideClientArea).ConfigureAwait(false);
            await Run("TrayOpenHideExitPoliciesAreExact", TrayOpenHideExitPoliciesAreExact).ConfigureAwait(false);
            await Run("ApplicationUsesCustomIcon", ApplicationUsesCustomIcon).ConfigureAwait(false);
            await Run("FanProfilesSelectSaveDeleteAndRestore", FanProfilesSelectSaveDeleteAndRestore).ConfigureAwait(false);
            await Run("FanProfileButtonsRenderNamesAndHideAddAtLimit", FanProfileButtonsRenderNamesAndHideAddAtLimit).ConfigureAwait(false);
            await Run("ApplyCapabilitiesKeepsFanButtonLayout", ApplyCapabilitiesKeepsFanButtonLayout).ConfigureAwait(false);
            await Run("FanGridFillsFansCard", FanGridFillsFansCard).ConfigureAwait(false);
            await Run("LightingEnableRowsStayCompact", LightingEnableRowsStayCompact).ConfigureAwait(false);
            await Run("ChoiceButtonsUseCustomCenteredPaint", ChoiceButtonsUseCustomCenteredPaint).ConfigureAwait(false);
            await Run("StatusTilesKeepLeftAlignedBlockCenteredInColumn", StatusTilesKeepLeftAlignedBlockCenteredInColumn).ConfigureAwait(false);
            await Run("FanCurveEditorLabelsAndButtonsFit", FanCurveEditorLabelsAndButtonsFit).ConfigureAwait(false);
        }

        private static async Task Run(string name, Func<Task> test)
        {
            try
            {
                await test().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(name + ": " + exception.Message, exception);
            }
        }

        private static async Task OnlyOneHardwareOperationRunsAtOnce()
        {
            var fanStarted = Pending<bool>();
            var releaseFan = Pending<FanApplyResult>();
            var calls = new List<string>();
            var coordinator = Create(
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan");
                    fanStarted.TrySetResult(true);
                    return releaseFan.Task;
                },
                applyCharge: limit =>
                {
                    calls.Add("charge");
                    return Task.FromResult(Success());
                });

            var fan = coordinator.SetFanMode(FanMode.Normal);
            await fanStarted.Task.ConfigureAwait(false);
            var charge = coordinator.SetChargeLimit(ChargeLimit.Lifespan);

            TestAssert.Equal(1, calls.Count);
            releaseFan.SetResult(SuccessfulFanResult());
            await Task.WhenAll(fan, charge).ConfigureAwait(false);

            TestAssert.Equal("fan", calls[0]);
            TestAssert.Equal("charge", calls[1]);
        }

        private static async Task PendingBlockIntentUsesNewestValue()
        {
            var fanStarted = Pending<bool>();
            var releaseFan = Pending<FanApplyResult>();
            var overlays = new List<PowerOverlayMode>();
            var coordinator = Create(
                applyFan: (mode, snapshot) =>
                {
                    fanStarted.TrySetResult(true);
                    return releaseFan.Task;
                },
                applyOverlay: mode =>
                {
                    overlays.Add(mode);
                    return Task.FromResult(Success());
                });

            var fan = coordinator.SetFanMode(FanMode.Normal);
            await fanStarted.Task.ConfigureAwait(false);
            var balanced = coordinator.SetPowerOverlay(PowerOverlayMode.Balanced);
            var saver = coordinator.SetPowerOverlay(PowerOverlayMode.Saver);

            TestAssert.Equal(PowerOverlayMode.Saver, coordinator.PowerOverlay.Desired);
            releaseFan.SetResult(SuccessfulFanResult());
            await Task.WhenAll(fan, balanced, saver).ConfigureAwait(false);

            TestAssert.Equal(1, overlays.Count);
            TestAssert.Equal(PowerOverlayMode.Saver, overlays[0]);
        }

        private static async Task OverlayStateChangesFromDesiredToApplyingToConfirmed()
        {
            var started = Pending<bool>();
            var release = Pending<OperationResult>();
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(
                settings: settings,
                applyOverlay: mode =>
                {
                    started.TrySetResult(true);
                    return release.Task;
                });

            var apply = coordinator.SetPowerOverlay(PowerOverlayMode.Balanced);
            TestAssert.Equal(PowerOverlayMode.Balanced, coordinator.PowerOverlay.Desired);
            await started.Task.ConfigureAwait(false);
            TestAssert.Equal(ApplyState.Applying, coordinator.PowerOverlay.State);
            TestAssert.Equal(true, coordinator.PowerOverlay.HasApplying);
            TestAssert.Equal(false, coordinator.PowerOverlay.HasConfirmed);

            release.SetResult(Success());
            TestAssert.True(await apply.ConfigureAwait(false), "Successful overlay operation must report success.");
            TestAssert.Equal(ApplyState.Confirmed, coordinator.PowerOverlay.State);
            TestAssert.Equal(PowerOverlayMode.Balanced, coordinator.PowerOverlay.Confirmed);
            TestAssert.Equal(false, coordinator.PowerOverlay.HasApplying);
            TestAssert.Equal(true, coordinator.PowerOverlay.HasConfirmed);
            TestAssert.Equal(null, coordinator.PowerOverlay.LastError);
            TestAssert.Equal(PowerOverlayMode.Balanced, settings.PowerOverlay);
        }

        private static async Task PowerPlanSelectionPersistsAfterConfirm()
        {
            var applied = new List<PowerPlanMode>();
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(
                settings: settings,
                applyPowerPlan: mode =>
                {
                    applied.Add(mode);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.SetPowerPlan(PowerPlanMode.UltimatePerformance).ConfigureAwait(false), "Power plan apply must confirm.");
            TestAssert.Equal(PowerPlanMode.UltimatePerformance, coordinator.PowerPlan.Confirmed);
            TestAssert.Equal(PowerPlanMode.UltimatePerformance, settings.PowerPlan);
            TestAssert.Equal(1, applied.Count);
            TestAssert.Equal(PowerPlanMode.UltimatePerformance, applied[0]);
        }

        private static async Task PreWriteFailurePreservesConfirmedStateAndDoesNotSave()
        {
            var calls = 0;
            var saves = 0;
            var coordinator = Create(
                applyOverlay: mode =>
                {
                    calls++;
                    return Task.FromResult(calls == 1 ? Success() : Failure(false, "before write"));
                },
                save: settings => saves++);

            TestAssert.True(await coordinator.SetPowerOverlay(PowerOverlayMode.Balanced).ConfigureAwait(false), "Initial overlay must confirm.");
            TestAssert.Equal(false, await coordinator.SetPowerOverlay(PowerOverlayMode.Saver).ConfigureAwait(false));

            TestAssert.Equal(1, saves);
            TestAssert.Equal(PowerOverlayMode.Balanced, coordinator.PowerOverlay.Confirmed);
            TestAssert.Equal(true, coordinator.PowerOverlay.HasConfirmed);
            TestAssert.Equal(ApplyState.Unknown, coordinator.PowerOverlay.State);
            TestAssert.Equal("before write", coordinator.PowerOverlay.LastError);
        }

        private static async Task PostWriteFailureMarksPartialAndDoesNotSave()
        {
            var calls = 0;
            var saves = 0;
            var coordinator = Create(
                applyOverlay: mode =>
                {
                    calls++;
                    return Task.FromResult(calls == 1 ? Success() : Failure(true, "after write"));
                },
                save: settings => saves++);

            await coordinator.SetPowerOverlay(PowerOverlayMode.Balanced).ConfigureAwait(false);
            TestAssert.Equal(false, await coordinator.SetPowerOverlay(PowerOverlayMode.Saver).ConfigureAwait(false));

            TestAssert.Equal(1, saves);
            TestAssert.Equal(PowerOverlayMode.Balanced, coordinator.PowerOverlay.Confirmed);
            TestAssert.Equal(ApplyState.Partial, coordinator.PowerOverlay.State);
            TestAssert.Equal("after write", coordinator.PowerOverlay.LastError);
        }

        private static async Task SaveFailureAfterHardwareSuccessDoesNotConfirm()
        {
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(
                settings: settings,
                save: saved => { throw new InvalidOperationException("disk unavailable"); });

            TestAssert.Equal(false, await coordinator.SetPowerOverlay(PowerOverlayMode.Saver).ConfigureAwait(false));

            TestAssert.Equal(ApplyState.Partial, coordinator.PowerOverlay.State);
            TestAssert.Equal(false, coordinator.PowerOverlay.HasConfirmed);
            TestAssert.Equal("disk unavailable", coordinator.PowerOverlay.LastError);
            TestAssert.Equal(PowerOverlayMode.Balanced, settings.PowerOverlay);
        }

        private static async Task DeadlineMarksUnknownBeforeUnderlyingCallDrains()
        {
            var started = Pending<bool>();
            var release = Pending<OperationResult>();
            var deadline = Pending<bool>();
            var calls = 0;
            var saves = 0;
            var coordinator = Create(
                deadline: timeout => deadline.Task,
                save: settings => saves++,
                applyOverlay: mode =>
                {
                    calls++;
                    started.TrySetResult(true);
                    return release.Task;
                });

            var apply = coordinator.SetPowerOverlay(PowerOverlayMode.Balanced);
            await started.Task.ConfigureAwait(false);
            deadline.SetResult(true);

            TestAssert.Equal(false, await apply.ConfigureAwait(false));
            TestAssert.Equal(ApplyState.Unknown, coordinator.PowerOverlay.State);
            TestAssert.Equal(1, calls);

            release.SetResult(Success());
            await coordinator.WaitForIdle().ConfigureAwait(false);
            TestAssert.Equal(ApplyState.Unknown, coordinator.PowerOverlay.State);
            TestAssert.Equal(0, saves);
        }

        private static async Task TimedOutCallPreventsLaterHardwareOverlap()
        {
            var overlayStarted = Pending<bool>();
            var releaseOverlay = Pending<OperationResult>();
            var deadline = Pending<bool>();
            var calls = new List<string>();
            var coordinator = Create(
                deadline: timeout => deadline.Task,
                applyOverlay: mode =>
                {
                    calls.Add("overlay");
                    overlayStarted.TrySetResult(true);
                    return releaseOverlay.Task;
                },
                applyCharge: limit =>
                {
                    calls.Add("charge");
                    return Task.FromResult(Success());
                });

            var overlay = coordinator.SetPowerOverlay(PowerOverlayMode.Balanced);
            await overlayStarted.Task.ConfigureAwait(false);
            deadline.SetResult(true);
            await overlay.ConfigureAwait(false);
            var charge = coordinator.SetChargeLimit(ChargeLimit.Lifespan);

            TestAssert.Equal(1, calls.Count);
            releaseOverlay.SetResult(Success());
            TestAssert.True(await charge.ConfigureAwait(false), "Charge must run after the timed-out call drains.");
            TestAssert.Equal("overlay", calls[0]);
            TestAssert.Equal("charge", calls[1]);
        }

        private static async Task ProfileWritesOverlayThenDynamicBoostThenCpu()
        {
            var calls = new List<string>();
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                applyOverlay: mode =>
                {
                    calls.Add("overlay:" + mode);
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                });

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            TestAssert.True(await coordinator.SetProfile(SystemProfile.Turbo).ConfigureAwait(false), "Safe Turbo profile must apply.");

            TestAssert.Equal(3, calls.Count);
            TestAssert.Equal("overlay:Performance", calls[0]);
            TestAssert.Equal("dynamic:True", calls[1]);
            TestAssert.Equal("cpu:six", calls[2]);
        }

        private static async Task FailedProfileCpuDoesNotConfirmOrPersistProfile()
        {
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                applyCpu: target => Task.FromResult(Failure(true, "CPU rejected")));

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            TestAssert.Equal(false, await coordinator.SetProfile(SystemProfile.Gaming).ConfigureAwait(false));

            TestAssert.Equal(ApplyState.Partial, coordinator.Profile.State);
            TestAssert.Equal(SystemProfile.Creator, settings.Profile);
        }

        private static async Task GamingProfileUsesDefaultDynamicBoostOnDespiteSavedManualOff()
        {
            var settings = AppSettings.CreateDefaults();
            settings.DynamicBoost = false;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                applyOverlay: mode =>
                {
                    calls.Add("overlay:" + mode);
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                });

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            TestAssert.True(await coordinator.SetProfile(SystemProfile.Gaming).ConfigureAwait(false), "Gaming profile must apply its normative defaults.");

            TestAssert.Equal("overlay:Balanced", calls[0]);
            TestAssert.Equal("dynamic:True", calls[1]);
            TestAssert.Equal("cpu:three", calls[2]);
        }

        private static async Task ProfileSaveFailureCannotBeMaskedByLaterIndependentSaves()
        {
            var settings = AppSettings.CreateDefaults();
            var saves = 0;
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                save: saved =>
                {
                    saves++;
                    if (saves == 2)
                    {
                        throw new InvalidOperationException("overlay save failed");
                    }
                });

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            TestAssert.Equal(false, await coordinator.SetProfile(SystemProfile.Gaming).ConfigureAwait(false));

            TestAssert.True(coordinator.Profile.State != ApplyState.Confirmed, "A failed profile-stage persistence must not confirm the profile.");
            TestAssert.Equal(SystemProfile.Creator, settings.Profile);
        }

        private static async Task RestoreAppliesEverydayBlocksWhenOverlayUnavailable()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Turbo;
            settings.PowerPlan = PowerPlanMode.UltimatePerformance;
            settings.DynamicBoost = true;
            settings.ChargeLimit = ChargeLimit.Balanced;
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 20;
            settings.RearLightEnabled = true;
            settings.RearBrightness = 10;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                discover: () =>
                {
                    calls.Add("discover");
                    return Task.FromResult(true);
                },
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan:" + mode);
                    return Task.FromResult(SuccessfulFanResult());
                },
                applyOverlay: mode =>
                {
                    calls.Add("overlay");
                    return Task.FromResult(Failure(false, "overlay unused"));
                },
                applyPowerPlan: mode =>
                {
                    calls.Add("power-plan:" + mode);
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu");
                    return Task.FromResult(Success());
                },
                applyCharge: limit =>
                {
                    calls.Add("charge:" + limit);
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    calls.Add(zone + ":" + enabled + ":" + brightness);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.Restore().ConfigureAwait(false), "Everyday restore must succeed without overlay or CPU.");
            TestAssert.Equal("discover", calls[0]);
            TestAssert.True(!calls.Contains("overlay"), "Restore must not call unused overlay.");
            TestAssert.True(!calls.Contains("cpu"), "Restore must not call CPUOC.");
            TestAssert.Equal("fan:Turbo", calls[1]);
            TestAssert.Equal("power-plan:UltimatePerformance", calls[2]);
            TestAssert.Equal("dynamic:True", calls[3]);
            TestAssert.Equal("charge:Balanced", calls[4]);
            TestAssert.Equal("Keyboard:True:20", calls[5]);
            TestAssert.Equal("Rear:True:10", calls[6]);
            TestAssert.Equal(ApplyState.Confirmed, coordinator.DynamicBoost.State);
            TestAssert.Equal(ApplyState.Confirmed, coordinator.PowerPlan.State);
        }

        private static async Task RestoreDynamicFailureSkipsCpuButAppliesIndependentBlocks()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Normal;
            settings.Profile = SystemProfile.Gaming;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan");
                    return Task.FromResult(SuccessfulFanResult());
                },
                applyOverlay: mode =>
                {
                    calls.Add("overlay");
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic");
                    return Task.FromResult(Failure(true, "dynamic failed"));
                },
                applyCpu: target =>
                {
                    calls.Add("cpu");
                    return Task.FromResult(Success());
                },
                applyCharge: limit =>
                {
                    calls.Add("charge");
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    calls.Add(zone.ToString());
                    return Task.FromResult(Success());
                });

            TestAssert.Equal(false, await coordinator.Restore().ConfigureAwait(false));
            TestAssert.Equal("fan", calls[0]);
            TestAssert.Equal("dynamic", calls[1]);
            TestAssert.Equal("charge", calls[2]);
            TestAssert.Equal("Keyboard", calls[3]);
            TestAssert.Equal("Rear", calls[4]);
            TestAssert.True(!calls.Contains("overlay"), "Restore must not call unused overlay.");
            TestAssert.True(!calls.Contains("cpu"), "Failed Dynamic Boost must skip restore CPU.");
            TestAssert.True(coordinator.Profile.State != ApplyState.Confirmed, "Failed Dynamic Boost must not confirm the profile.");
        }

        private static async Task RestoreDoesNotApplyCpuProfiles()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Normal;
            settings.Profile = SystemProfile.Gaming;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan");
                    return Task.FromResult(SuccessfulFanResult());
                },
                applyOverlay: mode =>
                {
                    calls.Add("overlay");
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic");
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu");
                    return Task.FromResult(Failure(true, "cpu failed"));
                },
                applyCharge: limit =>
                {
                    calls.Add("charge");
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    calls.Add(zone.ToString());
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.Restore().ConfigureAwait(false), "Restore must succeed without CPUOC.");
            TestAssert.Equal("fan", calls[0]);
            TestAssert.Equal("dynamic", calls[1]);
            TestAssert.Equal("charge", calls[2]);
            TestAssert.Equal("Keyboard", calls[3]);
            TestAssert.Equal("Rear", calls[4]);
            TestAssert.True(!calls.Contains("overlay"), "Restore must not call unused overlay.");
            TestAssert.True(!calls.Contains("cpu"), "Restore must not call CPUOC.");
        }

        private static async Task ManualOverlayAndDynamicBoostIntentSurviveProfileDefaults()
        {
            var profileOverlayStarted = Pending<bool>();
            var releaseProfileOverlay = Pending<OperationResult>();
            var releaseManualOverlay = Pending<OperationResult>();
            var overlayCalls = 0;
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                applyOverlay: mode =>
                {
                    overlayCalls++;
                    if (overlayCalls == 1)
                    {
                        profileOverlayStarted.TrySetResult(true);
                        return releaseProfileOverlay.Task;
                    }

                    return releaseManualOverlay.Task;
                });

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            var profile = coordinator.SetProfile(SystemProfile.Gaming);
            await profileOverlayStarted.Task.ConfigureAwait(false);
            var overlay = coordinator.SetPowerOverlay(PowerOverlayMode.Saver);
            var dynamicBoost = coordinator.SetDynamicBoost(false);

            releaseProfileOverlay.SetResult(Success());
            TestAssert.True(await profile.ConfigureAwait(false), "Profile must finish after its own three stages.");
            TestAssert.Equal(PowerOverlayMode.Saver, coordinator.PowerOverlay.Desired);
            TestAssert.Equal(false, coordinator.DynamicBoost.Desired);

            releaseManualOverlay.SetResult(Success());
            await Task.WhenAll(overlay, dynamicBoost).ConfigureAwait(false);
        }

        private static async Task RestoreFanFailureUsesNormalThenAppliesIndependentBlocks()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Turbo;
            settings.DynamicBoost = true;
            settings.ChargeLimit = ChargeLimit.Balanced;
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 20;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan:" + mode);
                    return Task.FromResult(mode == FanMode.Normal
                        ? SuccessfulFanResult()
                        : new FanApplyResult(false, true, 1, "target failed"));
                },
                applyOverlay: mode =>
                {
                    calls.Add("overlay");
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic");
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu");
                    return Task.FromResult(Success());
                },
                applyCharge: limit =>
                {
                    calls.Add("charge:" + limit);
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    calls.Add(zone + ":" + enabled + ":" + brightness);
                    return Task.FromResult(Success());
                });

            TestAssert.Equal(false, await coordinator.Restore().ConfigureAwait(false));

            TestAssert.Equal("fan:Turbo", calls[0]);
            TestAssert.Equal("fan:Normal", calls[1]);
            TestAssert.Equal("charge:Balanced", calls[2]);
            TestAssert.Equal("Keyboard:True:20", calls[3]);
            TestAssert.Equal("Rear:False:0", calls[4]);
            TestAssert.True(!calls.Contains("dynamic"), "Fan failure must skip Dynamic Boost On.");
            TestAssert.True(!calls.Contains("cpu"), "Restore must not call CPUOC.");
            TestAssert.True(!calls.Contains("overlay"), "Restore must not call unused overlay.");
            TestAssert.Equal(FanMode.Turbo, coordinator.Fan.Desired);
            TestAssert.Equal(FanMode.Normal, coordinator.Fan.Confirmed);
            TestAssert.Equal(ApplyState.Partial, coordinator.Fan.State);
            TestAssert.Equal(ApplyState.Confirmed, coordinator.Charge.State);
            TestAssert.Equal(ApplyState.Confirmed, coordinator.Keyboard.State);
            TestAssert.Equal(FanMode.Turbo, settings.FanMode);
        }

        private static async Task RestoreClearsKeyboardIdleDimmed()
        {
            var settings = AppSettings.CreateDefaults();
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 20;
            var coordinator = Create(settings: settings);

            TestAssert.True(await coordinator.ApplyKeyboardIdleDim(true).ConfigureAwait(false), "Idle dim must apply.");
            TestAssert.Equal(true, coordinator.KeyboardIdleDimmed);
            TestAssert.True(await coordinator.Restore().ConfigureAwait(false), "Restore must apply lighting.");
            TestAssert.Equal(false, coordinator.KeyboardIdleDimmed);
        }

        private static async Task NewerPendingIntentRemainsApplyingAfterOlderCompletion()
        {
            var firstStarted = Pending<bool>();
            var secondStarted = Pending<bool>();
            var releaseFirst = Pending<OperationResult>();
            var releaseSecond = Pending<OperationResult>();
            var calls = 0;
            var coordinator = Create(
                applyOverlay: mode =>
                {
                    calls++;
                    if (calls == 1)
                    {
                        firstStarted.SetResult(true);
                        return releaseFirst.Task;
                    }

                    secondStarted.SetResult(true);
                    return releaseSecond.Task;
                });

            var first = coordinator.SetPowerOverlay(PowerOverlayMode.Balanced);
            await firstStarted.Task.ConfigureAwait(false);
            var second = coordinator.SetPowerOverlay(PowerOverlayMode.Saver);
            releaseFirst.SetResult(Success());
            await secondStarted.Task.ConfigureAwait(false);

            TestAssert.Equal(PowerOverlayMode.Saver, coordinator.PowerOverlay.Desired);
            TestAssert.Equal(PowerOverlayMode.Saver, coordinator.PowerOverlay.Applying);
            TestAssert.Equal(true, coordinator.PowerOverlay.HasApplying);
            TestAssert.Equal(ApplyState.Applying, coordinator.PowerOverlay.State);

            releaseSecond.SetResult(Success());
            await Task.WhenAll(first, second).ConfigureAwait(false);
        }

        private static async Task SuccessfulNormalFailsafeKeepsTargetDesired()
        {
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(mode == FanMode.Normal
                    ? SuccessfulFanResult()
                    : new FanApplyResult(false, true, 1, "target failed")));

            TestAssert.Equal(false, await coordinator.SetFanMode(FanMode.Turbo).ConfigureAwait(false));

            TestAssert.Equal(FanMode.Turbo, coordinator.Fan.Desired);
            TestAssert.Equal(FanMode.Normal, coordinator.Fan.Confirmed);
            TestAssert.Equal(ApplyState.Partial, coordinator.Fan.State);
        }

        private static async Task FailsafeWriteFailureIsPartialAndReportsFailsafeError()
        {
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(mode == FanMode.Normal
                    ? new FanApplyResult(false, true, 1, "normal failed")
                    : new FanApplyResult(false, false, 0, "target rejected")));

            TestAssert.Equal(false, await coordinator.SetFanMode(FanMode.Turbo).ConfigureAwait(false));
            TestAssert.Equal(ApplyState.Partial, coordinator.Fan.State);
            TestAssert.True(
                coordinator.Fan.LastError != null && coordinator.Fan.LastError.IndexOf("normal failed", StringComparison.Ordinal) >= 0,
                "Fan state must expose the failed Normal failsafe error.");
        }

        private static async Task SaveFailureRollsBackFanAndLightingSettings()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Normal;
            settings.KeyboardEnabled = false;
            settings.KeyboardBrightness = 20;
            settings.RearLightEnabled = true;
            settings.RearBrightness = 40;
            var coordinator = Create(settings: settings, save: saved => { throw new InvalidOperationException("disk unavailable"); });

            TestAssert.Equal(false, await coordinator.SetFanMode(FanMode.Turbo).ConfigureAwait(false));
            TestAssert.Equal(FanMode.Normal, settings.FanMode);

            TestAssert.Equal(false, await coordinator.SetLighting(LightingZone.Keyboard, true, 30).ConfigureAwait(false));
            TestAssert.Equal(false, settings.KeyboardEnabled);
            TestAssert.Equal(20, settings.KeyboardBrightness);

            TestAssert.Equal(false, await coordinator.SetLighting(LightingZone.Rear, false, 0).ConfigureAwait(false));
            TestAssert.Equal(true, settings.RearLightEnabled);
            TestAssert.Equal(40, settings.RearBrightness);
        }

        private static async Task UnknownFansBlockUnsafeOperationsOnly()
        {
            var calls = new List<string>();
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(new FanApplyResult(false, false, 0, "fan unavailable")),
                applyOverlay: mode =>
                {
                    calls.Add("overlay:" + mode);
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                });

            TestAssert.Equal(false, await coordinator.SetProfile(SystemProfile.Creator).ConfigureAwait(false));
            TestAssert.Equal(false, await coordinator.SetProfile(SystemProfile.Gaming).ConfigureAwait(false));
            TestAssert.Equal(false, await coordinator.SetProfile(SystemProfile.Turbo).ConfigureAwait(false));
            TestAssert.Equal(false, await coordinator.SetPowerOverlay(PowerOverlayMode.Performance).ConfigureAwait(false));
            TestAssert.Equal(false, await coordinator.SetDynamicBoost(true).ConfigureAwait(false));
            TestAssert.True(await coordinator.SetPowerOverlay(PowerOverlayMode.Balanced).ConfigureAwait(false), "Balanced must remain available.");
            TestAssert.True(await coordinator.SetPowerOverlay(PowerOverlayMode.Saver).ConfigureAwait(false), "Saver must remain available.");
            TestAssert.True(await coordinator.SetDynamicBoost(false).ConfigureAwait(false), "Dynamic Boost Off must remain available.");
            TestAssert.True(await coordinator.SetProfile(SystemProfile.Meeting).ConfigureAwait(false), "Meeting must lower CPU with unknown fans.");
            TestAssert.True(await coordinator.SetProfile(SystemProfile.QuietSaving).ConfigureAwait(false), "QuietSaving must lower CPU with unknown fans.");

            TestAssert.Equal(9, calls.Count);
            TestAssert.Equal("overlay:Balanced", calls[0]);
            TestAssert.Equal("overlay:Saver", calls[1]);
            TestAssert.Equal("dynamic:False", calls[2]);
            TestAssert.Equal("overlay:Balanced", calls[3]);
            TestAssert.Equal("dynamic:False", calls[4]);
            TestAssert.Equal("cpu:dc", calls[5]);
            TestAssert.Equal("overlay:Saver", calls[6]);
            TestAssert.Equal("dynamic:False", calls[7]);
            TestAssert.Equal("cpu:dc", calls[8]);
        }

        private static async Task DynamicBoostOnAppliesSavedFanWhenUnconfirmed()
        {
            var calls = new List<string>();
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Turbo;
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan:" + mode);
                    return Task.FromResult(SuccessfulFanResult());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.SetDynamicBoost(true).ConfigureAwait(false),
                "Dynamic Boost On must apply the saved fan mode before the WMI write.");
            TestAssert.Equal(2, calls.Count);
            TestAssert.Equal("fan:Turbo", calls[0]);
            TestAssert.Equal("dynamic:True", calls[1]);
            TestAssert.Equal(true, coordinator.DynamicBoost.HasConfirmed);
            TestAssert.Equal(true, coordinator.DynamicBoost.Confirmed);
        }

        private static async Task GamingDynamicBoostDoesNotCallCpu()
        {
            var calls = new List<string>();
            var coordinator = Create(
                applyFan: (mode, snapshot) => Task.FromResult(SuccessfulFanResult()),
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                });

            await coordinator.SetFanMode(FanMode.Normal).ConfigureAwait(false);
            await coordinator.SetProfile(SystemProfile.Gaming).ConfigureAwait(false);
            calls.Clear();

            TestAssert.True(await coordinator.SetDynamicBoost(true).ConfigureAwait(false), "Gaming DB On must not call CPUOC.");
            TestAssert.Equal(1, calls.Count);
            TestAssert.Equal("dynamic:True", calls[0]);
            calls.Clear();
            TestAssert.True(await coordinator.SetDynamicBoost(false).ConfigureAwait(false), "Gaming DB Off must not call CPUOC.");
            TestAssert.Equal(1, calls.Count);
            TestAssert.Equal("dynamic:False", calls[0]);

            var unknownCalls = new List<string>();
            var unknown = Create(
                settings: new AppSettings { Profile = SystemProfile.Gaming },
                applyDynamicBoost: enabled =>
                {
                    unknownCalls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    unknownCalls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await unknown.SetDynamicBoost(false).ConfigureAwait(false), "Unknown fans still permit DB Off.");
            TestAssert.Equal(1, unknownCalls.Count);
            TestAssert.Equal("dynamic:False", unknownCalls[0]);
            TestAssert.Equal(ApplyState.Unknown, unknown.Profile.State);
        }

        private static async Task LightingFailureDoesNotRollbackConfirmedCharge()
        {
            var settings = AppSettings.CreateDefaults();
            var chargeCalls = 0;
            var coordinator = Create(
                settings: settings,
                applyCharge: limit =>
                {
                    chargeCalls++;
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                    Task.FromResult(Failure(true, "lighting failed")));

            TestAssert.True(await coordinator.SetChargeLimit(ChargeLimit.Lifespan).ConfigureAwait(false), "Charge must confirm before later lighting failure.");
            TestAssert.Equal(false, await coordinator.SetLighting(LightingZone.Keyboard, true, 30).ConfigureAwait(false));

            TestAssert.Equal(1, chargeCalls);
            TestAssert.Equal(ApplyState.Confirmed, coordinator.Charge.State);
            TestAssert.Equal(ChargeLimit.Lifespan, coordinator.Charge.Confirmed);
            TestAssert.Equal(ChargeLimit.Lifespan, settings.ChargeLimit);
        }

        private static async Task PreWriteLightingFailureExposesNoWriteForUiRollback()
        {
            var coordinator = Create(applyLighting: (zone, enabled, brightness) =>
                Task.FromResult(Failure(false, "fresh gate rejected")));

            TestAssert.Equal(false, await coordinator.SetLighting(LightingZone.Keyboard, true, 70).ConfigureAwait(false));
            TestAssert.Equal(ApplyState.Unknown, coordinator.Keyboard.State);
            TestAssert.Equal(false, coordinator.Keyboard.LastWriteOccurred);
        }

        private static async Task RestoreUsesSavedOrderAndSkipsUnavailableIdleOff()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Normal;
            settings.PowerOverlay = PowerOverlayMode.Saver;
            settings.DynamicBoost = false;
            settings.Profile = SystemProfile.QuietSaving;
            settings.ChargeLimit = ChargeLimit.Lifespan;
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 30;
            settings.RearLightEnabled = false;
            settings.RearBrightness = 0;
            settings.KeyboardIdleOffEnabled = true;
            var calls = new List<string>();
            var coordinator = Create(
                settings: settings,
                discover: () =>
                {
                    calls.Add("discover");
                    return Task.FromResult(true);
                },
                applyFan: (mode, snapshot) =>
                {
                    calls.Add("fan:" + mode);
                    return Task.FromResult(SuccessfulFanResult());
                },
                applyOverlay: mode =>
                {
                    calls.Add("overlay:" + mode);
                    return Task.FromResult(Success());
                },
                applyDynamicBoost: enabled =>
                {
                    calls.Add("dynamic:" + enabled);
                    return Task.FromResult(Success());
                },
                applyCpu: target =>
                {
                    calls.Add("cpu:" + target);
                    return Task.FromResult(Success());
                },
                applyCharge: limit =>
                {
                    calls.Add("charge:" + limit);
                    return Task.FromResult(Success());
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    calls.Add(zone + ":" + enabled + ":" + brightness);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.Restore().ConfigureAwait(false), "Saved restore must finish when every available operation succeeds.");

            TestAssert.Equal(6, calls.Count);
            TestAssert.Equal("discover", calls[0]);
            TestAssert.Equal("fan:Normal", calls[1]);
            TestAssert.Equal("dynamic:False", calls[2]);
            TestAssert.Equal("charge:Lifespan", calls[3]);
            TestAssert.Equal("Keyboard:True:30", calls[4]);
            TestAssert.Equal("Rear:False:0", calls[5]);
            TestAssert.True(!calls.Contains("overlay:Saver"), "Restore must not call unused overlay.");
            TestAssert.True(!calls.Exists(call => call.StartsWith("cpu:", StringComparison.Ordinal)), "Restore must not call CPUOC.");
        }

        private static Task DryRunDispatchIsClosedAndReadOnly()
        {
            TestAssert.Equal(ProgramMode.DryRun, AorusControl.Program.ParseArguments(new[] { "--dry-run" }));
            TestAssert.Equal(ProgramMode.Invalid, AorusControl.Program.ParseArguments(new[] { "--dry-run", "extra" }));

            var dryRun = 0;
            var forbidden = 0;
            var exitCode = AorusControl.Program.Run(
                new[] { "--dry-run" },
                () => { forbidden++; return new DiscoverySnapshot(); },
                () => forbidden++,
                value => { },
                (operation, detail, duration, errorCode) => { forbidden++; return null; },
                scenario => { forbidden++; return 1; },
                dryRunStartup: () => dryRun++);

            TestAssert.Equal(0, exitCode);
            TestAssert.Equal(1, dryRun);
            TestAssert.Equal(0, forbidden);
            return Task.CompletedTask;
        }

        private static Task LifecyclePolicyIsBounded()
        {
            TestAssert.Equal(TimeSpan.FromSeconds(3), LifecyclePolicy.StartupDelay);
            TestAssert.Equal(TimeSpan.FromSeconds(2), LifecyclePolicy.ResumeDelay);
            TestAssert.Equal(TimeSpan.FromSeconds(2), LifecyclePolicy.RetryDelay);
            TestAssert.Equal(TimeSpan.FromSeconds(2), LifecyclePolicy.AcDcDebounce);
            TestAssert.Equal(TimeSpan.FromSeconds(15), LifecyclePolicy.DiscoveryWindow);
            TestAssert.Equal(TimeSpan.FromSeconds(30), LifecyclePolicy.RestoreDeadline);
            TestAssert.Equal(6, LifecyclePolicy.MaxDiscoveryAttempts);

            var startup = LifecyclePolicy.DiscoveryOffsets(false);
            var resume = LifecyclePolicy.DiscoveryOffsets(true);
            TestAssert.Equal(6, startup.Count);
            TestAssert.Equal(6, resume.Count);
            TestAssert.Equal(TimeSpan.FromSeconds(3), startup[0]);
            TestAssert.Equal(TimeSpan.FromSeconds(13), startup[5]);
            TestAssert.Equal(TimeSpan.FromSeconds(2), resume[0]);
            TestAssert.Equal(TimeSpan.FromSeconds(12), resume[5]);
            TestAssert.True(startup[5] <= LifecyclePolicy.DiscoveryWindow, "Startup discovery must stay inside the 15 second window.");
            TestAssert.True(resume[5] <= LifecyclePolicy.DiscoveryWindow, "Resume discovery must stay inside the 15 second window.");
            TestAssert.Equal(TimeSpan.FromSeconds(1), LifecyclePolicy.DelayUntil(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2)));
            TestAssert.Equal(TimeSpan.Zero, LifecyclePolicy.DelayUntil(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4)));
            TestAssert.Equal(TimeSpan.FromSeconds(1), LifecyclePolicy.RemainingWindow(TimeSpan.FromSeconds(14)));
            TestAssert.Equal(TimeSpan.Zero, LifecyclePolicy.RemainingWindow(TimeSpan.FromSeconds(15)));
            TestAssert.True(LifecyclePolicy.IsPowerSourceChange(
                System.Windows.Forms.PowerLineStatus.Online, System.Windows.Forms.PowerLineStatus.Offline),
                "A real AC/DC edge must trigger the debounce.");
            TestAssert.True(!LifecyclePolicy.IsPowerSourceChange(
                System.Windows.Forms.PowerLineStatus.Online, System.Windows.Forms.PowerLineStatus.Online),
                "An unrelated status notification must not look like an AC/DC edge.");
            TestAssert.True(LifecyclePolicy.IsCurrentGeneration(4, 4), "Latest AC/DC debounce generation must run.");
            TestAssert.True(!LifecyclePolicy.IsCurrentGeneration(3, 4), "Superseded AC/DC debounce generation must not run.");
            return Task.CompletedTask;
        }

        private static async Task DryRunCoordinatorRecordsWithoutHardware()
        {
            var records = new List<string>();
            var coordinator = AorusControl.Program.CreateCoordinator(
                AppSettings.CreateDefaults(),
                settings => { },
                null,
                true,
                records.Add);

            TestAssert.True(await coordinator.SetChargeLimit(ChargeLimit.Balanced).ConfigureAwait(false),
                "Dry-run charge should complete through its recording delegate.");
            TestAssert.True(await coordinator.SetLighting(LightingZone.Keyboard, true, 30).ConfigureAwait(false),
                "Dry-run lighting should complete through its recording delegate.");
            TestAssert.Equal(2, records.Count);
            TestAssert.Equal("charge:Balanced", records[0]);
            TestAssert.Equal("lighting:Keyboard:True:30", records[1]);
        }

        private static Task SecondInstanceSignalsWithoutStartingController()
        {
            var signals = 0;
            var starts = 0;
            TestAssert.Equal(false, SingleInstanceDecision.Run(false, () => signals++, () => starts++));
            TestAssert.Equal(1, signals);
            TestAssert.Equal(0, starts);

            TestAssert.Equal(true, SingleInstanceDecision.Run(true, () => signals++, () => starts++));
            TestAssert.Equal(1, signals);
            TestAssert.Equal(1, starts);
            return Task.CompletedTask;
        }

        private static Task UiCapabilitiesFollowPhysicalEvidence()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanTableBytes = new byte[]
            {
                38, 50, 53, 61, 66, 91, 76, 125, 82, 155,
                86, 187, 91, 226, 91, 226, 91, 226, 91, 226,
                91, 226, 91, 226, 91, 226, 91, 226, 91, 226
            };
            var discovery = new DiscoverySnapshot
            {
                Model = DeviceDiscovery.SupportedModel,
                Processes = ProcessProbeState.Clear,
                KeyboardEnumerationComplete = true,
                RearEnumerationComplete = true,
                WmiSetClassAvailable = true,
                WmiSetInstanceAvailable = true,
                WmiSetMethods = new HashSet<string>(StringComparer.Ordinal)
                {
                    "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetNvThermalTarget",
                    "SetFixedFanSpeed", "SetGPUFanDuty", "SetFanIndexValue",
                    "SetChargePolicy", "SetChargeStop", "SetDynamicBoostStatus"
                }
            };
            discovery.KeyboardCandidates.Add(new HidCandidate(0x0414, 0x7A3F, 0xFF01, 1, 9, "opaque-keyboard"));
            discovery.RearCandidates.Add(new HidCandidate(0x0414, 0x7A42, 0xFF01, 1, 9, "opaque-rear"));

            var capabilities = UiCapabilities.ForNormal(settings, discovery);
            TestAssert.Equal(false, capabilities.ProfilesAvailable);
            TestAssert.Equal(true, capabilities.FansAvailable);
            TestAssert.Equal(false, capabilities.PowerAvailable);
            TestAssert.Equal(true, capabilities.DynamicBoostAvailable);
            TestAssert.Equal(true, capabilities.PowerPlanAvailable);
            TestAssert.Equal(true, capabilities.ChargeAvailable);
            TestAssert.Equal(true, capabilities.KeyboardAvailable);
            TestAssert.Equal(true, capabilities.RearAvailable);
            TestAssert.Equal(true, capabilities.IdleAvailable);
            TestAssert.Equal(true, capabilities.DynamicVisible);

            discovery.Processes = ProcessProbeState.GccRunning;
            capabilities = UiCapabilities.ForNormal(settings, discovery);
            TestAssert.Equal(false, capabilities.FansAvailable);
            TestAssert.Equal(false, capabilities.ChargeAvailable);
            TestAssert.Equal(false, capabilities.DynamicBoostAvailable);
            TestAssert.Equal(false, capabilities.KeyboardAvailable);
            TestAssert.Equal(false, capabilities.RearAvailable);
            TestAssert.Equal(false, capabilities.IdleAvailable);
            TestAssert.True(capabilities.KeyboardReason.IndexOf("GCC", StringComparison.OrdinalIgnoreCase) >= 0, "Conflict reason must name GCC.");
            return Task.CompletedTask;
        }

        private static Task ChoiceButtonsMarkDesiredOrConfirmedMode()
        {
            var fan = new BlockState<FanMode> { Desired = FanMode.Turbo };
            TestAssert.Equal(FanMode.Turbo, (FanMode)MainForm.DisplayedChoice(fan));
            fan.HasConfirmed = true;
            fan.Confirmed = FanMode.Normal;
            TestAssert.Equal(FanMode.Normal, (FanMode)MainForm.DisplayedChoice(fan));
            fan.HasApplying = true;
            fan.Applying = FanMode.Gaming;
            TestAssert.Equal(FanMode.Gaming, (FanMode)MainForm.DisplayedChoice(fan));

            var panel = new FlowLayoutPanel();
            var normal = new Button { Tag = FanMode.Normal, UseVisualStyleBackColor = true };
            var turbo = new Button { Tag = FanMode.Turbo, UseVisualStyleBackColor = true };
            panel.Controls.Add(normal);
            panel.Controls.Add(turbo);
            MainForm.MarkChoiceButtons(panel, FanMode.Turbo);
            TestAssert.True(MainForm.IsChoiceMarked(turbo), "Desired/current fan button must look selected.");
            TestAssert.True(!MainForm.IsChoiceMarked(normal), "Other fan buttons must stay unselected.");

            var charge = new FlowLayoutPanel();
            var full = new Button { Tag = ChargeLimit.Full, UseVisualStyleBackColor = true };
            var limited = new Button { Tag = ChargeLimit.Balanced, UseVisualStyleBackColor = true };
            charge.Controls.Add(full);
            charge.Controls.Add(limited);
            MainForm.MarkChoiceButtons(charge, ChargeLimit.Balanced);
            TestAssert.True(MainForm.IsChoiceMarked(limited), "Current charge button must look selected.");
            TestAssert.True(!MainForm.IsChoiceMarked(full), "Other charge buttons must stay unselected.");

            TestAssert.Equal("Тихий", MainForm.FanModeName(FanMode.Quiet));
            TestAssert.Equal("Обычный", MainForm.FanModeName(FanMode.Normal));
            TestAssert.Equal("Игра", MainForm.FanModeName(FanMode.Gaming));
            TestAssert.Equal("Турбо", MainForm.FanModeName(FanMode.Turbo));
            TestAssert.Equal("Пользовательский", MainForm.FanModeName(FanMode.DynamicCustom));
            TestAssert.True(MainForm.FanModeHint(FanMode.Quiet).IndexOf("тише", StringComparison.OrdinalIgnoreCase) >= 0, "Quiet hint.");
            TestAssert.Equal("100%", MainForm.ChargeLimitName(ChargeLimit.Full));
            TestAssert.True(MainForm.ChargeLimitHint(ChargeLimit.Balanced).IndexOf("80", StringComparison.Ordinal) >= 0, "80% hint.");
            TestAssert.Equal("Максимум", MainForm.PowerPlanShortName(PowerPlanMode.UltimatePerformance));
            var unsetPlan = new BlockState<PowerPlanMode>();
            TestAssert.Equal(null, MainForm.DisplayedPowerPlan(unsetPlan, false));
            TestAssert.Equal(PowerPlanMode.PowerSaver, (PowerPlanMode)MainForm.DisplayedPowerPlan(unsetPlan, true));

            var toggles = new FlowLayoutPanel();
            var off = new Button { Tag = false };
            var on = new Button { Tag = true };
            toggles.Controls.Add(off);
            toggles.Controls.Add(on);
            MainForm.MarkChoiceButtons(toggles, false);
            TestAssert.True(MainForm.IsChoiceMarked(off), "Off must stay selected.");
            TestAssert.True(off.BackColor != MainForm.ThemeAccent, "Off must not use the on accent.");
            MainForm.MarkChoiceButtons(toggles, true);
            TestAssert.True(MainForm.IsChoiceMarked(on), "On must look selected.");
            TestAssert.Equal(MainForm.ThemeAccent, on.BackColor);
            TestAssert.True(MainForm.FormatStatusLine("план", ApplyState.Unknown, null).IndexOf("подтвержден", StringComparison.OrdinalIgnoreCase) < 0,
                "Unknown status must not say confirmed.");
            TestAssert.True(MainForm.FormatStatusLine("зарядка", ApplyState.Confirmed, null).IndexOf("подтвержден", StringComparison.OrdinalIgnoreCase) < 0,
                "Confirmed status must not say confirmed.");
            TestAssert.True(MainForm.FormatStatusLine("зарядка", ApplyState.Partial, "сбой").IndexOf("сбой", StringComparison.Ordinal) >= 0,
                "Partial status must keep the error.");
            return Task.CompletedTask;
        }

        private static Task CoordinatorSeedsDesiredFromSavedSettings()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanMode = FanMode.Turbo;
            settings.ChargeLimit = ChargeLimit.Balanced;
            settings.PowerPlan = PowerPlanMode.UltimatePerformance;
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 60;
            settings.RearLightEnabled = false;
            settings.RearBrightness = 10;
            var coordinator = Create(settings: settings);
            TestAssert.Equal(FanMode.Turbo, coordinator.Fan.Desired);
            TestAssert.Equal(ChargeLimit.Balanced, coordinator.Charge.Desired);
            TestAssert.Equal(PowerPlanMode.UltimatePerformance, coordinator.PowerPlan.Desired);
            TestAssert.Equal(true, coordinator.Keyboard.Desired.Enabled);
            TestAssert.Equal(60, coordinator.Keyboard.Desired.Brightness);
            TestAssert.Equal(false, coordinator.Rear.Desired.Enabled);
            TestAssert.Equal(FanMode.Turbo, (FanMode)MainForm.DisplayedChoice(coordinator.Fan));
            TestAssert.Equal(ChargeLimit.Balanced, (ChargeLimit)MainForm.DisplayedChoice(coordinator.Charge));
            return Task.CompletedTask;
        }

        private static Task WriteCommandsRequireExclusiveApplicationInstance()
        {
            var writes = 0;
            TestAssert.Equal(3, AorusControl.Program.RunExclusiveWriteCommand(false, message => { }, () => { writes++; return 0; }));
            TestAssert.Equal(0, writes);
            TestAssert.Equal(0, AorusControl.Program.RunExclusiveWriteCommand(true, message => { }, () => { writes++; return 0; }));
            TestAssert.Equal(1, writes);
            return Task.CompletedTask;
        }

        private static Task WindowCloseAndGccAutostartPoliciesAreExact()
        {
            TestAssert.Equal(true, MainForm.ShouldHideOnClose(false, System.Windows.Forms.CloseReason.UserClosing));
            TestAssert.Equal(false, MainForm.ShouldHideOnClose(true, System.Windows.Forms.CloseReason.UserClosing));
            TestAssert.Equal(false, MainForm.ShouldHideOnClose(false, System.Windows.Forms.CloseReason.WindowsShutDown));

            TestAssert.Equal(true, AorusControl.Program.IsGccRunEntry("GCC", null));
            TestAssert.Equal(true, AorusControl.Program.IsGccRunEntry("vendor", "\"C:\\Program Files\\GIGABYTE\\Control Center\\GCC.exe\" --background"));
            TestAssert.Equal(false, AorusControl.Program.IsGccRunEntry("MyGCC", "C:\\Tools\\Other.exe"));
            TestAssert.Equal(false, AorusControl.Program.IsGccRunEntry("vendor", "C:\\Tools\\GCCHelper.exe"));
            return Task.CompletedTask;
        }

        private static Task ElevatedAutostartUsesHighestPrivilegesLogonTask()
        {
            const string exe = @"D:\My Apps & Tools\AorusControl.exe";
            const string sid = "S-1-5-21-1-2-3-1001";
            var taskXml = new System.Xml.XmlDocument();
            taskXml.LoadXml(Autostart.BuildTaskXml(exe, sid));
            var ns = new System.Xml.XmlNamespaceManager(taskXml.NameTable);
            ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
            var root = taskXml.DocumentElement;
            TestAssert.Equal("false", root.SelectSingleNode("t:Settings/t:DisallowStartIfOnBatteries", ns).InnerText);
            TestAssert.Equal("false", root.SelectSingleNode("t:Settings/t:StopIfGoingOnBatteries", ns).InnerText);
            TestAssert.Equal(1, root.SelectNodes("t:Triggers/t:LogonTrigger", ns).Count);
            TestAssert.Equal("HighestAvailable", root.SelectSingleNode("t:Principals/t:Principal/t:RunLevel", ns).InnerText);
            TestAssert.Equal("InteractiveToken", root.SelectSingleNode("t:Principals/t:Principal/t:LogonType", ns).InnerText);
            TestAssert.Equal(sid, root.SelectSingleNode("t:Principals/t:Principal/t:UserId", ns).InnerText);
            TestAssert.Equal(exe, root.SelectSingleNode("t:Actions/t:Exec/t:Command", ns).InnerText);
            TestAssert.Equal("--autostart", root.SelectSingleNode("t:Actions/t:Exec/t:Arguments", ns).InnerText);

            var run = true;
            var task = false;
            string created = null;
            var actions = new Autostart.Actions
            {
                RunExists = () => run,
                TaskExists = () => task,
                CreateTask = path =>
                {
                    created = path;
                    task = true;
                    return true;
                },
                DeleteTask = () => { task = false; },
                DeleteRun = () => { run = false; }
            };

            TestAssert.Equal(true, Autostart.IsEnabled(actions));
            TestAssert.Equal(true, Autostart.Apply(true, exe, actions));
            TestAssert.Equal(exe, created);
            TestAssert.Equal(false, run);
            TestAssert.Equal(true, task);
            TestAssert.Equal(true, Autostart.IsEnabled(actions));

            TestAssert.Equal(false, Autostart.Apply(false, exe, actions));
            TestAssert.Equal(false, run);
            TestAssert.Equal(false, task);
            TestAssert.Equal(false, Autostart.IsEnabled(actions));
            return Task.CompletedTask;
        }

        private static Task AutostartHidesWindowAndMinimizesThrottleStop()
        {
            const string exe = @"D:\Apps\AorusControl.exe";
            var create = Autostart.BuildTaskXml(exe, "S-1-5-21-1-2-3-1001");
            TestAssert.Equal(true, create.IndexOf("--autostart", StringComparison.Ordinal) >= 0);
            TestAssert.Equal(true, create.IndexOf("<LogonTrigger", StringComparison.OrdinalIgnoreCase) >= 0);
            TestAssert.Equal(true, create.IndexOf("<RunLevel>HighestAvailable</RunLevel>", StringComparison.OrdinalIgnoreCase) >= 0);
            TestAssert.Equal(true, create.IndexOf(exe, StringComparison.Ordinal) >= 0);

            TestAssert.Equal(ProgramMode.Normal, AorusControl.Program.ParseArguments(new[] { "--autostart" }));
            TestAssert.Equal(true, TrayApplicationContext.ShouldShowMainWindow(false));
            TestAssert.Equal(false, TrayApplicationContext.ShouldShowMainWindow(true));
            TestAssert.Equal(true, TrayApplicationContext.ShouldBindContextMainForm(false));
            TestAssert.Equal(false, TrayApplicationContext.ShouldBindContextMainForm(true));

            var startInfo = ThrottleStopLaunch.CreateStartInfo(exe);
            TestAssert.Equal(System.Diagnostics.ProcessWindowStyle.Minimized, startInfo.WindowStyle);
            TestAssert.Equal(exe, startInfo.FileName);
            return Task.CompletedTask;
        }

        private static Task ThrottleStopStartsOnceOnlyWhenCheckedAndIdle()
        {
            var directory = Path.Combine(Path.GetTempPath(), "aorus-ts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var path = Path.Combine(directory, "ThrottleStop.exe");
                File.WriteAllBytes(path, new byte[0]);
                var other = Path.Combine(directory, "notepad.exe");
                File.WriteAllBytes(other, new byte[0]);

                TestAssert.Equal(true, ThrottleStopLaunch.ShouldStart(true, path, false));
                TestAssert.Equal(false, ThrottleStopLaunch.ShouldStart(false, path, false));
                TestAssert.Equal(false, ThrottleStopLaunch.ShouldStart(true, path, true));
                TestAssert.Equal(false, ThrottleStopLaunch.ShouldStart(true, "", false));
                TestAssert.Equal(false, ThrottleStopLaunch.ShouldStart(true, other, false));

                var starts = new List<string>();
                TestAssert.Equal(null, ThrottleStopLaunch.TryStart(true, path, () => false, starts.Add));
                TestAssert.Equal(1, starts.Count);
                TestAssert.Equal(path, starts[0]);
                TestAssert.Equal(null, ThrottleStopLaunch.TryStart(true, path, () => true, starts.Add));
                TestAssert.Equal(1, starts.Count);
                TestAssert.Equal(null, ThrottleStopLaunch.TryStart(false, path, () => false, starts.Add));
                TestAssert.Equal("ThrottleStop не указан.", ThrottleStopLaunch.TryStart(true, null, () => false, starts.Add));
                TestAssert.Equal("ThrottleStop не найден.", ThrottleStopLaunch.TryStart(true, other, () => false, starts.Add));
                TestAssert.Equal(1, starts.Count);
            }
            finally
            {
                try
                {
                    Directory.Delete(directory, true);
                }
                catch
                {
                }
            }

            return Task.CompletedTask;
        }

        private static Task TelemetryDecodeAndFormatMatchLiveContract()
        {
            TestAssert.Equal(69, TelemetryDisplay.DecodeTemperature((ushort)69));
            TestAssert.Equal(56, TelemetryDisplay.DecodeTemperature((ushort)56));
            TestAssert.Equal(null, TelemetryDisplay.DecodeTemperature((ushort)0));
            TestAssert.Equal(null, TelemetryDisplay.DecodeTemperature((ushort)200));
            TestAssert.Equal(null, TelemetryDisplay.DecodeTemperature(null));

            TestAssert.Equal(3358, TelemetryDisplay.DecodeRpm((ushort)7693));
            TestAssert.Equal(3581, TelemetryDisplay.DecodeRpm((ushort)64781));
            TestAssert.Equal(0, TelemetryDisplay.DecodeRpm((ushort)0));
            TestAssert.Equal(null, TelemetryDisplay.DecodeRpm(null));

            TestAssert.Equal(53, TelemetryDisplay.DecodeDutyPercent((byte)122));
            TestAssert.Equal(100, TelemetryDisplay.DecodeDutyPercent((byte)229));
            TestAssert.Equal(0, TelemetryDisplay.DecodeDutyPercent((byte)0));
            TestAssert.Equal(null, TelemetryDisplay.DecodeDutyPercent(null));

            TestAssert.Equal("69°", TelemetryDisplay.FormatTemperature(69));
            TestAssert.Equal("—", TelemetryDisplay.FormatTemperature(null));
            TestAssert.Equal("загрузка 3%", TelemetryDisplay.FormatLoad(3));
            TestAssert.Equal("—", TelemetryDisplay.FormatLoad(null));
            TestAssert.Equal("53%", TelemetryDisplay.FormatFanPercent(53, 53));
            TestAssert.Equal("53% / 60%", TelemetryDisplay.FormatFanPercent(53, 60));
            TestAssert.Equal("—", TelemetryDisplay.FormatFanPercent(null, null));
            TestAssert.Equal("3358 / 3581 об/мин", TelemetryDisplay.FormatFanRpm(3358, 3581));
            TestAssert.Equal("—", TelemetryDisplay.FormatFanRpm(null, null));
            return Task.CompletedTask;
        }

        private static Task KeyboardIdlePolicyMatchesLastInput()
        {
            TestAssert.Equal(KeyboardIdleAction.None, KeyboardIdleMonitor.Decide(true, true, false, TimeSpan.FromSeconds(59)));
            TestAssert.Equal(KeyboardIdleAction.Dim, KeyboardIdleMonitor.Decide(true, true, false, TimeSpan.FromMinutes(1)));
            TestAssert.Equal(KeyboardIdleAction.None, KeyboardIdleMonitor.Decide(true, true, true, TimeSpan.FromMinutes(2)));
            TestAssert.Equal(KeyboardIdleAction.Restore, KeyboardIdleMonitor.Decide(true, true, true, TimeSpan.Zero));
            TestAssert.Equal(KeyboardIdleAction.None, KeyboardIdleMonitor.Decide(false, true, false, TimeSpan.FromMinutes(5)));
            TestAssert.Equal(KeyboardIdleAction.Restore, KeyboardIdleMonitor.Decide(false, true, true, TimeSpan.FromMinutes(5)));
            TestAssert.Equal(KeyboardIdleAction.None, KeyboardIdleMonitor.Decide(true, false, false, TimeSpan.FromMinutes(5)));
            TestAssert.Equal(KeyboardIdleAction.None, KeyboardIdleMonitor.Decide(true, false, true, TimeSpan.Zero));
            KeyboardIdleMonitor.NoteActivity();
            TestAssert.True(KeyboardIdleMonitor.ReadIdleDuration() < TimeSpan.FromSeconds(1), "Activity must reset idle time.");
            return Task.CompletedTask;
        }

        private static async Task IdleDimDoesNotPersistKeyboardOff()
        {
            var settings = AppSettings.CreateDefaults();
            var writes = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyLighting: (zone, enabled, brightness) =>
                {
                    writes.Add(zone + ":" + enabled + ":" + brightness);
                    return Task.FromResult(Success());
                });

            TestAssert.True(await coordinator.SetLighting(LightingZone.Keyboard, true, 40).ConfigureAwait(false), "Initial lighting apply must succeed.");
            TestAssert.Equal(true, settings.KeyboardEnabled);
            TestAssert.Equal(40, settings.KeyboardBrightness);
            TestAssert.Equal(false, coordinator.KeyboardIdleDimmed);

            TestAssert.True(await coordinator.ApplyKeyboardIdleDim(true).ConfigureAwait(false), "Idle dim must succeed.");
            TestAssert.Equal(true, coordinator.KeyboardIdleDimmed);
            TestAssert.Equal(true, settings.KeyboardEnabled);
            TestAssert.Equal(40, settings.KeyboardBrightness);
            TestAssert.Equal(true, coordinator.Keyboard.HasConfirmed && coordinator.Keyboard.Confirmed.Enabled);

            TestAssert.True(await coordinator.ApplyKeyboardIdleDim(false).ConfigureAwait(false), "Idle restore must succeed.");
            TestAssert.Equal(false, coordinator.KeyboardIdleDimmed);
            TestAssert.Equal(true, settings.KeyboardEnabled);
            TestAssert.Equal("Keyboard:True:40", writes[0]);
            TestAssert.Equal("Keyboard:False:40", writes[1]);
            TestAssert.Equal("Keyboard:True:40", writes[2]);
        }

        private static async Task DuplicateIdleApplyJoinsPendingInsteadOfFailing()
        {
            var fanStarted = Pending<bool>();
            var releaseFan = Pending<FanApplyResult>();
            var writes = 0;
            var settings = AppSettings.CreateDefaults();
            settings.KeyboardEnabled = true;
            settings.KeyboardBrightness = 40;
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    fanStarted.TrySetResult(true);
                    return releaseFan.Task;
                },
                applyLighting: (zone, enabled, brightness) =>
                {
                    writes++;
                    return Task.FromResult(Success());
                });

            var fan = coordinator.SetFanMode(FanMode.Normal);
            await fanStarted.Task.ConfigureAwait(false);
            var first = coordinator.ApplyKeyboardIdleDim(true);
            var second = coordinator.ApplyKeyboardIdleDim(true);
            releaseFan.SetResult(SuccessfulFanResult());
            TestAssert.True(await first.ConfigureAwait(false), "First idle apply must not be cancelled.");
            TestAssert.True(await second.ConfigureAwait(false), "Duplicate idle apply must join the pending write.");
            TestAssert.Equal(1, writes);
            TestAssert.Equal(true, coordinator.KeyboardIdleDimmed);
            await fan.ConfigureAwait(false);
        }

        private static Task BrightnessStepsAreTenPercent()
        {
            TestAssert.Equal(30, MainForm.StepBrightness(40, -10));
            TestAssert.Equal(50, MainForm.StepBrightness(40, 10));
            TestAssert.Equal(0, MainForm.StepBrightness(0, -10));
            TestAssert.Equal(100, MainForm.StepBrightness(100, 10));
            TestAssert.Equal(40, MainForm.StepBrightness(43, 0));
            TestAssert.Equal(0, MainForm.StepBrightness(-4, 0));
            TestAssert.Equal(100, MainForm.StepBrightness(107, 0));
            for (var brightness = 0; brightness <= 100; brightness += 10)
            {
                TestAssert.Equal(0, MainForm.StepBrightness(brightness, 0) % 10);
            }

            return Task.CompletedTask;
        }

        private static Task DryRunFooterControlsFitInsideClientArea()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            var coordinator = Create();
            using (var form = new MainForm(
                coordinator,
                AppSettings.CreateDefaults(),
                UiCapabilities.ForDryRun(AppSettings.CreateDefaults()),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();
                TestAssert.Equal(true, form.RetryVisible);
                TestAssert.Equal(true, form.SettingsVisible);
                TestAssert.True(form.RetrySize.Width <= 40 && form.RetrySize.Height <= 40, "Refresh must stay a small icon.");
                TestAssert.True(
                    form.ClientSize.Height <= 740,
                    "Client height must be <= 740, actual " + form.ClientSize + ".");
                TestAssert.True(
                    form.ClientSize.Width > form.ClientSize.Height,
                    "Window must be wider than tall, actual " + form.ClientSize + ".");
                TestAssert.True(
                    form.MinimumSize.Height <= 620,
                    "Minimum height must be <= 620, actual " + form.MinimumSize + ".");
                form.AssertFooterFits();
                form.AssertHorizontalLayout();
                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static Task TrayOpenHideExitPoliciesAreExact()
        {
            TestAssert.Equal(true, AorusControl.Program.AutomaticRestoreEnabled);
            TestAssert.Equal(true, TrayApplicationContext.ShouldRestoreAfterDiscovery(true, false));
            TestAssert.Equal(false, TrayApplicationContext.ShouldRestoreAfterDiscovery(true, true));
            TestAssert.Equal(false, TrayApplicationContext.ShouldRestoreAfterDiscovery(false, false));
            TestAssert.Equal(false, TrayApplicationContext.CanReapplySaved(false, true, false));
            TestAssert.Equal(false, TrayApplicationContext.CanReapplySaved(true, true, true));
            TestAssert.Equal(false, TrayApplicationContext.CanReapplySaved(true, false, false));
            TestAssert.Equal(true, TrayApplicationContext.CanReapplySaved(true, true, false));
            TestAssert.Equal(true, TrayApplicationContext.ShouldOpenFromTrayClick(System.Windows.Forms.MouseButtons.Left));
            TestAssert.Equal(false, TrayApplicationContext.ShouldOpenFromTrayClick(System.Windows.Forms.MouseButtons.Right));
            TestAssert.Equal(true, TrayApplicationContext.CreateMenuItem("Открыть", null).AutoSize);
            TestAssert.Equal(false, Array.IndexOf(TrayApplicationContext.TrayMenuLabels, TrayApplicationContext.DiscoverLabel) >= 0);
            TestAssert.Equal(false, Array.IndexOf(TrayApplicationContext.TrayMenuLabels, TrayApplicationContext.AutostartLabel) >= 0);

            var coordinator = Create();
            using (var form = new MainForm(
                coordinator,
                AppSettings.CreateDefaults(),
                UiCapabilities.ForDryRun(AppSettings.CreateDefaults()),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();
                form.Hide();
                TestAssert.Equal(false, form.Visible);
                form.ShowFromTray();
                System.Windows.Forms.Application.DoEvents();
                TestAssert.Equal(true, form.Visible);
                form.ExitFromTray();
                System.Windows.Forms.Application.DoEvents();
                TestAssert.Equal(true, form.IsDisposed);
            }

            return Task.CompletedTask;
        }

        private static Task CombinedStatusRequiresEveryBlockConfirmed()
        {
            TestAssert.Equal(ApplyState.Confirmed, MainForm.AggregateStates(
                ApplyState.Confirmed, ApplyState.Confirmed, ApplyState.Confirmed));
            TestAssert.Equal(ApplyState.Unknown, MainForm.AggregateStates(
                ApplyState.Confirmed, ApplyState.Unknown, ApplyState.Confirmed));
            TestAssert.Equal(ApplyState.Applying, MainForm.AggregateStates(
                ApplyState.Confirmed, ApplyState.Applying, ApplyState.Unknown));
            TestAssert.Equal(ApplyState.Partial, MainForm.AggregateStates(
                ApplyState.Confirmed, ApplyState.Partial, ApplyState.Confirmed));
            return Task.CompletedTask;
        }

        private static Task ApplicationUsesCustomIcon()
        {
            using (var icon = AppIcon.Load())
            {
                TestAssert.True(icon != null, "App icon must load.");
                TestAssert.True(icon.Handle != System.Drawing.SystemIcons.Application.Handle,
                    "App icon must not be the Windows default.");
            }

            return Task.CompletedTask;
        }

        private static async Task FanProfilesSelectSaveDeleteAndRestore()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanTableBytes = FanProfiles.DefaultRampBytes;
            FanProfiles.MigrateLegacy(settings);
            var other = (byte[])FanProfiles.DefaultRampBytes.Clone();
            other[1] = 40;
            var draft = FanProfiles.CreateDraft(settings);
            string error;
            TestAssert.True(FanProfiles.TryCommit(settings, draft.WithBytes(other), out error), error);

            var applied = new List<string>();
            var coordinator = Create(
                settings: settings,
                applyFan: (mode, snapshot) =>
                {
                    applied.Add(mode + ":" + (snapshot == null ? "none" : BitConverter.ToString(snapshot.Bytes)));
                    return Task.FromResult(SuccessfulFanResult());
                });

            TestAssert.True(await coordinator.SelectFanProfile(draft.Id).ConfigureAwait(false), "Select must apply.");
            TestAssert.Equal(FanMode.DynamicCustom, settings.FanMode);
            TestAssert.Equal(draft.Id, settings.ActiveFanProfileId);
            TestAssert.SequenceEqual(other, settings.FanTableBytes);
            TestAssert.Equal(1, applied.Count);
            TestAssert.True(applied[0].StartsWith("DynamicCustom:", StringComparison.Ordinal), applied[0]);

            var renamed = draft.WithName("Ночной").WithBytes(other);
            TestAssert.True(await coordinator.SaveFanProfile(renamed).ConfigureAwait(false), "Active save must apply.");
            TestAssert.Equal("Ночной", FanProfiles.Find(settings, draft.Id).Name);
            TestAssert.Equal(2, applied.Count);

            var imported = FanProfiles.Find(settings, FanProfiles.ImportedId);
            var inactive = imported.WithName("Свой").WithBytes(FanProfiles.DefaultRampBytes);
            TestAssert.True(await coordinator.SaveFanProfile(inactive).ConfigureAwait(false), "Inactive save must persist.");
            TestAssert.Equal(2, applied.Count);
            TestAssert.SequenceEqual(other, settings.FanTableBytes);

            TestAssert.True(await coordinator.DeleteFanProfile(draft.Id).ConfigureAwait(false), "Delete active must switch.");
            TestAssert.Equal(FanProfiles.ImportedId, settings.ActiveFanProfileId);
            TestAssert.Equal(FanMode.DynamicCustom, settings.FanMode);
            TestAssert.SequenceEqual(FanProfiles.DefaultRampBytes, settings.FanTableBytes);
            TestAssert.Equal(3, applied.Count);

            TestAssert.True(!await coordinator.DeleteFanProfile(FanProfiles.ImportedId).ConfigureAwait(false), "Last profile stays.");
            TestAssert.Equal(3, applied.Count);

            var created = coordinator.CreateFanProfileDraft();
            TestAssert.Equal(1, settings.FanProfiles.Count);
            TestAssert.True(await coordinator.SaveFanProfile(created).ConfigureAwait(false), "New save must apply.");
            TestAssert.Equal(2, settings.FanProfiles.Count);
            TestAssert.Equal(created.Id, settings.ActiveFanProfileId);
            TestAssert.Equal(4, applied.Count);

            applied.Clear();
            TestAssert.True(await coordinator.Restore().ConfigureAwait(false), "Restore must apply active custom.");
            TestAssert.Equal(1, applied.Count);
            TestAssert.True(applied[0].Contains(BitConverter.ToString(created.Bytes)), applied[0]);
        }

        private static Task FanProfileButtonsRenderNamesAndHideAddAtLimit()
        {
            var settings = AppSettings.CreateDefaults();
            settings.FanTableBytes = FanProfiles.DefaultRampBytes;
            FanProfiles.MigrateLegacy(settings);
            settings.FanMode = FanMode.DynamicCustom;
            settings.ActiveFanProfileId = FanProfiles.ImportedId;
            var coordinator = Create(settings: settings);
            using (var form = new MainForm(
                coordinator,
                settings,
                UiCapabilities.ForDryRun(settings),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                var labels = form.FanChoiceLabels();
                TestAssert.True(Array.IndexOf(labels, "Свой") >= 0, "Imported profile name must be a button.");
                TestAssert.True(Array.IndexOf(labels, "+") >= 0, "Add must be visible below the limit.");
                TestAssert.Equal(FanProfiles.ImportedId, MainForm.DisplayedFanSelection(coordinator.Fan, settings));
            }

            while (settings.FanProfiles.Count < FanProfiles.MaxCount)
            {
                string error;
                TestAssert.True(FanProfiles.TryCommit(settings, FanProfiles.CreateDraft(settings), out error), error);
            }

            coordinator = Create(settings: settings);
            using (var form = new MainForm(
                coordinator,
                settings,
                UiCapabilities.ForDryRun(settings),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                TestAssert.True(Array.IndexOf(form.FanChoiceLabels(), "+") < 0, "Add must hide at 6 profiles.");
            }

            return Task.CompletedTask;
        }

        private static Task ApplyCapabilitiesKeepsFanButtonLayout()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            var settings = AppSettings.CreateDefaults();
            var capabilities = UiCapabilities.ForDryRun(settings);
            var coordinator = Create();
            using (var form = new MainForm(
                coordinator,
                settings,
                capabilities,
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                var count = form.FanChoiceCount();
                TestAssert.True(count >= 5, "Need at least 5 fan buttons before refresh, actual " + count + ".");
                var sampleWidth = form.FanChoiceWidth(1);
                TestAssert.True(sampleWidth >= 32, "First non-quiet fan button width before refresh must be >= 32, actual " + sampleWidth + ".");

                form.ApplyCapabilities(capabilities);
                System.Windows.Forms.Application.DoEvents();

                TestAssert.Equal(count, form.FanChoiceCount());
                for (var index = 0; index < count; index++)
                {
                    var width = form.FanChoiceWidth(index);
                    TestAssert.True(
                        width >= 32,
                        "Fan button " + index + " width collapsed after ApplyCapabilities: " + width + ".");
                    var cell = form.FanChoiceCell(index);
                    TestAssert.Equal(index % 4, cell.Column);
                    TestAssert.Equal(index / 4, cell.Row);
                    var bounds = form.FanChoiceBounds(index);
                    if (index % 4 != 0)
                    {
                        TestAssert.True(
                            bounds.X > 0,
                            "Fan button " + index + " must not stack at X=0 after ApplyCapabilities: " + bounds + ".");
                    }

                    if (index / 4 != 0)
                    {
                        TestAssert.True(
                            bounds.Y > 0,
                            "Fan button " + index + " must not stack at Y=0 after ApplyCapabilities: " + bounds + ".");
                    }
                }

                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static Task FanGridFillsFansCard()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            var settings = AppSettings.CreateDefaults();
            var capabilities = UiCapabilities.ForDryRun(settings);
            var coordinator = Create();
            using (var form = new MainForm(
                coordinator,
                settings,
                capabilities,
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                AssertFanGridFillsCard(form, "after Show");
                form.ApplyCapabilities(capabilities);
                System.Windows.Forms.Application.DoEvents();
                AssertFanGridFillsCard(form, "after ApplyCapabilities");

                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static void AssertFanGridFillsCard(MainForm form, string when)
        {
            TestAssert.True(
                form.FanButtonsHeight >= 110 && form.FanButtonsHeight <= 130,
                "Fan grid height must be 110..130 " + when + ", actual " + form.FanButtonsHeight + ".");
            var count = form.FanChoiceCount();
            TestAssert.True(count >= 5, "Need fan buttons " + when + ", actual " + count + ".");
            for (var index = 0; index < count; index++)
            {
                var height = form.FanChoiceHeight(index);
                TestAssert.True(
                    height >= 54 && height <= 62,
                    "Fan button " + index + " height must be 54..62 " + when + ", actual " + height + ".");
            }

            TestAssert.True(
                form.CardAt(0, 2).Height >= 120,
                "Keyboard card height must be >= 120 " + when + ", actual " + form.CardAt(0, 2).Height + ".");
        }

        private static Task LightingEnableRowsStayCompact()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            var settings = AppSettings.CreateDefaults();
            var capabilities = UiCapabilities.ForDryRun(settings);
            var coordinator = Create();
            using (var form = new MainForm(
                coordinator,
                settings,
                capabilities,
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                TestAssert.True(
                    form.KeyboardEnableButtonsHeight <= 56,
                    "Keyboard enable row height must be <= 56, actual " + form.KeyboardEnableButtonsHeight + ".");
                TestAssert.True(
                    form.RearEnableButtonsHeight <= 56,
                    "Rear enable row height must be <= 56, actual " + form.RearEnableButtonsHeight + ".");

                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static Task ChoiceButtonsUseCustomCenteredPaint()
        {
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(settings: settings);
            using (var form = new MainForm(
                coordinator,
                settings,
                UiCapabilities.ForDryRun(settings),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                Control off = form.KeyboardOffButton();
                TestAssert.True(!(off is Button), "KeyboardOffButton() must not be Button.");
                TestAssert.True(off is TextTile, "KeyboardOffButton() must be TextTile.");
                TestAssert.True(off is Panel, "KeyboardOffButton() must be Panel.");
                TestAssert.True(off.Controls.Count > 0, "TextTile must host a child Label.");
                TestAssert.True(off.Controls[0] is Label, "KeyboardOffButton().Controls[0] must be Label.");
                var caption = (Label)off.Controls[0];
                TestAssert.Equal(ContentAlignment.MiddleCenter, caption.TextAlign);
                TestAssert.Equal(DockStyle.Fill, caption.Dock);

                var percent = form.KeyboardBrightnessPercent();
                TestAssert.True(percent is TextTile, "KeyboardBrightnessPercent() must be TextTile.");
                TestAssert.True(percent.Controls.Count > 0, "Percent TextTile must host a child Label.");
                TestAssert.True(percent.Controls[0] is Label, "Percent child must be Label.");
                TestAssert.Equal(ContentAlignment.MiddleCenter, ((Label)percent.Controls[0]).TextAlign);
            }

            return Task.CompletedTask;
        }

        private static Task StatusTilesKeepLeftAlignedBlockCenteredInColumn()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            var settings = AppSettings.CreateDefaults();
            var coordinator = Create(settings: settings);
            using (var form = new MainForm(
                coordinator,
                settings,
                UiCapabilities.ForDryRun(settings),
                true,
                enabled => Tuple.Create(enabled, (string)null)))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(0, 0);
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                var statusCard = (TableLayoutPanel)form.CardAt(0, 0);
                AssertStatusTileBlockCentered(statusCard, "CPU", "66°", "загрузка 2%");
                AssertStatusTileBlockCentered(statusCard, "GPU", "71°", "загрузка 18%");
                AssertStatusTileBlockCentered(statusCard, "Вентиляторы", "34%", "2100 об/мин");
                AssertStatusTileBlockCentered(statusCard, "ОЗУ", "12,3 ГБ", "загрузка 38%");

                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static Task FanCurveEditorLabelsAndButtonsFit()
        {
            Application.EnableVisualStyles();
            var profile = new FanProfile("draft", "Черновик", FanProfiles.DefaultRampBytes);
            using (var form = new FanCurveEditorForm(profile, true))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(0, 0);
                form.Show();
                Application.DoEvents();

                TestAssert.True(
                    form.ClientSize.Width >= 720,
                    "Client width must be >= 720, actual " + form.ClientSize + ".");

                Button save = null;
                Label nameLabel = null;
                TextBox nameBox = null;
                Panel chart = null;
                var pending = new Queue<Control>();
                pending.Enqueue(form);
                while (pending.Count > 0)
                {
                    var parent = pending.Dequeue();
                    foreach (Control control in parent.Controls)
                    {
                        pending.Enqueue(control);
                        var button = control as Button;
                        if (button != null && button.Text == "Сохранить")
                        {
                            save = button;
                        }

                        var label = control as Label;
                        if (label != null && label.Text == "Имя")
                        {
                            nameLabel = label;
                        }

                        var box = control as TextBox;
                        if (box != null)
                        {
                            nameBox = box;
                        }

                        if (control.GetType() == typeof(Panel))
                        {
                            var panel = (Panel)control;
                            if (chart == null || panel.Height > chart.Height)
                            {
                                chart = panel;
                            }
                        }
                    }
                }

                TestAssert.True(save != null, "Save button must exist.");
                TestAssert.True(nameLabel != null, "Name label must exist.");
                TestAssert.True(nameBox != null, "Name textbox must exist.");
                TestAssert.True(chart != null, "Chart panel must exist.");
                TestAssert.True(
                    chart.Height >= 480,
                    "Chart must fill leftover space, height " + chart.Height + ".");
                TestAssert.True(
                    save.Height >= 44,
                    "Save button height must be >= 44, actual " + save.Height + ".");
                TestAssert.True(
                    save.Width >= TextRenderer.MeasureText("Сохранить", form.Font).Width,
                    "Save button must fit its caption, width " + save.Width + ".");
                TestAssert.True(
                    nameLabel.Right < nameBox.Left,
                    "Name label must not overlap the textbox.");
                form.Hide();
            }

            return Task.CompletedTask;
        }

        private static void AssertStatusTileBlockCentered(
            TableLayoutPanel statusCard,
            string name,
            string valueText,
            string detailText)
        {
            Control tile = null;
            foreach (Control child in statusCard.Controls)
            {
                if (child.AccessibleName == name)
                {
                    tile = child;
                    break;
                }
            }

            TestAssert.True(tile != null, "Missing status tile " + name + ".");
            TestAssert.True(
                statusCard.ColumnCount == 4 && tile.Width >= (statusCard.DisplayRectangle.Width / 4) - tile.Margin.Horizontal - 1,
                name + " tile must fill its quarter, tile.Width=" + tile.Width + " statusCard.Width=" + statusCard.Width + ".");

            var labels = new List<Label>();
            CollectLabels(tile, labels);
            TestAssert.True(labels.Count == 3, name + " tile must have 3 labels, actual " + labels.Count + ".");

            Label title = null;
            Label value = null;
            Label detail = null;
            foreach (var label in labels)
            {
                if (label.Text == name)
                {
                    title = label;
                }
                else if (label.Font.Size >= 16F)
                {
                    value = label;
                }
                else
                {
                    detail = label;
                }
            }

            TestAssert.True(title != null, name + " name label missing.");
            TestAssert.True(value != null, name + " value label missing.");
            TestAssert.True(detail != null, name + " detail label missing.");

            value.Text = valueText;
            detail.Text = detailText;
            tile.PerformLayout();
            statusCard.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            foreach (var label in labels)
            {
                TestAssert.True(label.AutoSize, name + " label must be AutoSize.");
                TestAssert.True(
                    label.TextAlign != ContentAlignment.MiddleCenter,
                    name + " label must not be MiddleCenter, actual " + label.TextAlign + ".");
            }

            var titleBounds = BoundsOnAncestor(title, tile);
            var valueBounds = BoundsOnAncestor(value, tile);
            var detailBounds = BoundsOnAncestor(detail, tile);
            var blockLeft = Math.Min(titleBounds.Left, Math.Min(valueBounds.Left, detailBounds.Left));
            var blockRight = Math.Max(titleBounds.Right, Math.Max(valueBounds.Right, detailBounds.Right));
            var blockCenter = (blockLeft + blockRight) / 2.0;
            var tileCenter = tile.Width / 2.0;
            TestAssert.True(
                Math.Abs(blockCenter - tileCenter) <= 24,
                name + " block must be centered in tile: blockCenter=" + blockCenter +
                " tileCenter=" + tileCenter + " tileWidth=" + tile.Width +
                " block=" + blockLeft + ".." + blockRight + ".");

            var leftSpread = Math.Max(titleBounds.Left, Math.Max(valueBounds.Left, detailBounds.Left))
                - Math.Min(titleBounds.Left, Math.Min(valueBounds.Left, detailBounds.Left));
            TestAssert.True(
                leftSpread <= 8,
                name + " rows must share one left edge, spread=" + leftSpread + ".");
        }

        private static void CollectLabels(Control parent, List<Label> labels)
        {
            foreach (Control child in parent.Controls)
            {
                var label = child as Label;
                if (label != null)
                {
                    labels.Add(label);
                }

                CollectLabels(child, labels);
            }
        }

        private static Rectangle BoundsOnAncestor(Control control, Control ancestor)
        {
            var x = control.Left;
            var y = control.Top;
            var current = control.Parent;
            while (current != null && current != ancestor)
            {
                x += current.Left;
                y += current.Top;
                current = current.Parent;
            }

            TestAssert.True(current == ancestor, "Control is not a descendant of the tile.");
            return new Rectangle(x, y, control.Width, control.Height);
        }

        private static ControlCoordinator Create(
            AppSettings settings = null,
            Func<FanMode, FanTableSnapshot, Task<FanApplyResult>> applyFan = null,
            Func<PowerOverlayMode, Task<OperationResult>> applyOverlay = null,
            Func<PowerPlanMode, Task<OperationResult>> applyPowerPlan = null,
            Func<bool, Task<OperationResult>> applyDynamicBoost = null,
            Func<string, Task<OperationResult>> applyCpu = null,
            Func<ChargeLimit, Task<OperationResult>> applyCharge = null,
            Func<LightingZone, bool, int, Task<OperationResult>> applyLighting = null,
            Func<Task<bool>> discover = null,
            Func<TimeSpan, Task> deadline = null,
            Action<AppSettings> save = null)
        {
            return new ControlCoordinator(settings ?? AppSettings.CreateDefaults(), TimeSpan.FromSeconds(5), new ControlCoordinator.Dependencies
            {
                ApplyFan = applyFan ?? ((mode, snapshot) => Task.FromResult(SuccessfulFanResult())),
                ApplyOverlay = applyOverlay ?? (mode => Task.FromResult(Success())),
                ApplyPowerPlan = applyPowerPlan,
                ApplyDynamicBoost = applyDynamicBoost ?? (enabled => Task.FromResult(Success())),
                ApplyCpu = applyCpu ?? (target => Task.FromResult(Success())),
                ApplyCharge = applyCharge ?? (limit => Task.FromResult(Success())),
                ApplyLighting = applyLighting ?? ((zone, enabled, brightness) => Task.FromResult(Success())),
                Discover = discover ?? (() => Task.FromResult(true)),
                Deadline = deadline ?? (timeout => new TaskCompletionSource<bool>().Task),
                SaveSettings = save ?? (saved => { })
            });
        }

        private static OperationResult Success()
        {
            return new OperationResult(true, true, null);
        }

        private static OperationResult Failure(bool anyWriteOccurred, string error)
        {
            return new OperationResult(false, anyWriteOccurred, error);
        }

        private static FanApplyResult SuccessfulFanResult()
        {
            return new FanApplyResult(true, true, 1, null);
        }

        private static TaskCompletionSource<T> Pending<T>()
        {
            return new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
