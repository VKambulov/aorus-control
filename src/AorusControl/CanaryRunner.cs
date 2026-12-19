using System;
using System.Threading;
using AorusControl.Hardware;

namespace AorusControl
{
    internal enum CanaryScenario
    {
        None = 0,
        LightingKeyboardCycle = 1,
        LightingRearCycle = 2,
        LightingIdleEnable = 3,
        LightingIdleDisable = 4,
        FanNormal = 5,
        FanQuietCycle = 6,
        FanGamingCycle = 7,
        FanTurboCycle = 8,
        FanDynamicCycle = 9,
        OverlayCycle = 10,
        DynamicBoostCycle = 11,
        Charge100Cycle = 12,
        Charge80Cycle = 13,
        Charge60Cycle = 14,
        CpuDcCycle = 15,
        CpuTwoCycle = 16,
        CpuThreeCycle = 17,
        CpuSixCycle = 18
    }

    internal static class CanaryRunner
    {
        internal sealed class Dependencies
        {
            internal Func<DiscoverySnapshot> Discover { get; set; }
            internal LightingWriter Writer { get; set; }
            internal Func<string, string, TimeSpan, int?, string> WriteLog { get; set; }
            internal Action<TimeSpan> Delay { get; set; }
            internal Action<string> Output { get; set; }
            internal FanController FanController { get; set; }
            internal Func<FanMode, FanTableSnapshot, FanApplyResult> ApplyFan { get; set; }
            internal Func<FanTableSnapshot> ReadFanTable { get; set; }
            internal Action<FanTableSnapshot> DisplayFanTable { get; set; }
            internal Func<bool> HasConfirmedSafeFanState { get; set; }
            internal Func<PowerOverlayMode, bool> ApplyOverlay { get; set; }
            internal Func<PowerOverlayMode, bool> ConfirmOverlay { get; set; }
            internal Func<bool, bool> ApplyDynamicBoost { get; set; }
            internal Func<ChargeLimit, bool> ApplyCharge { get; set; }
            internal Func<ChargePolicyState> ReadChargePolicy { get; set; }
            internal Func<string, bool> ApplyCpu { get; set; }
            internal bool LoggingFailed { get; set; }
        }

        internal static bool TryParseArguments(string[] arguments, out CanaryScenario scenario)
        {
            scenario = default(CanaryScenario);
            if (arguments == null || arguments.Length != 3 ||
                !string.Equals(arguments[0], "--canary", StringComparison.Ordinal) ||
                !string.Equals(arguments[2], "--acknowledge-hardware-write", StringComparison.Ordinal))
            {
                return false;
            }

            return TryParseName(arguments[1], out scenario);
        }

        internal static bool TryParseName(string name, out CanaryScenario scenario)
        {
            scenario = default(CanaryScenario);
            switch (name)
            {
                case "lighting-keyboard-cycle":
                    scenario = CanaryScenario.LightingKeyboardCycle;
                    return true;
                case "lighting-rear-cycle":
                    scenario = CanaryScenario.LightingRearCycle;
                    return true;
                case "lighting-idle-enable":
                    scenario = CanaryScenario.LightingIdleEnable;
                    return true;
                case "lighting-idle-disable":
                    scenario = CanaryScenario.LightingIdleDisable;
                    return true;
                case "fan-normal":
                    scenario = CanaryScenario.FanNormal;
                    return true;
                case "fan-quiet-cycle":
                    scenario = CanaryScenario.FanQuietCycle;
                    return true;
                case "fan-gaming-cycle":
                    scenario = CanaryScenario.FanGamingCycle;
                    return true;
                case "fan-turbo-cycle":
                    scenario = CanaryScenario.FanTurboCycle;
                    return true;
                case "fan-dynamic-cycle":
                    scenario = CanaryScenario.FanDynamicCycle;
                    return true;
                case "overlay-cycle":
                    scenario = CanaryScenario.OverlayCycle;
                    return true;
                case "dynamic-boost-cycle":
                    scenario = CanaryScenario.DynamicBoostCycle;
                    return true;
                case "charge-100-cycle":
                    scenario = CanaryScenario.Charge100Cycle;
                    return true;
                case "charge-80-cycle":
                    scenario = CanaryScenario.Charge80Cycle;
                    return true;
                case "charge-60-cycle":
                    scenario = CanaryScenario.Charge60Cycle;
                    return true;
                case "cpu-dc-cycle":
                    scenario = CanaryScenario.CpuDcCycle;
                    return true;
                case "cpu-two-cycle":
                    scenario = CanaryScenario.CpuTwoCycle;
                    return true;
                case "cpu-three-cycle":
                    scenario = CanaryScenario.CpuThreeCycle;
                    return true;
                case "cpu-six-cycle":
                    scenario = CanaryScenario.CpuSixCycle;
                    return true;
                default:
                    return false;
            }
        }

        internal static string Name(CanaryScenario scenario)
        {
            switch (scenario)
            {
                case CanaryScenario.LightingKeyboardCycle:
                    return "lighting-keyboard-cycle";
                case CanaryScenario.LightingRearCycle:
                    return "lighting-rear-cycle";
                case CanaryScenario.LightingIdleEnable:
                    return "lighting-idle-enable";
                case CanaryScenario.LightingIdleDisable:
                    return "lighting-idle-disable";
                case CanaryScenario.FanNormal:
                    return "fan-normal";
                case CanaryScenario.FanQuietCycle:
                    return "fan-quiet-cycle";
                case CanaryScenario.FanGamingCycle:
                    return "fan-gaming-cycle";
                case CanaryScenario.FanTurboCycle:
                    return "fan-turbo-cycle";
                case CanaryScenario.FanDynamicCycle:
                    return "fan-dynamic-cycle";
                case CanaryScenario.OverlayCycle:
                    return "overlay-cycle";
                case CanaryScenario.DynamicBoostCycle:
                    return "dynamic-boost-cycle";
                case CanaryScenario.Charge100Cycle:
                    return "charge-100-cycle";
                case CanaryScenario.Charge80Cycle:
                    return "charge-80-cycle";
                case CanaryScenario.Charge60Cycle:
                    return "charge-60-cycle";
                case CanaryScenario.CpuDcCycle:
                    return "cpu-dc-cycle";
                case CanaryScenario.CpuTwoCycle:
                    return "cpu-two-cycle";
                case CanaryScenario.CpuThreeCycle:
                    return "cpu-three-cycle";
                case CanaryScenario.CpuSixCycle:
                    return "cpu-six-cycle";
                default:
                    return null;
            }
        }

        internal static int Run(CanaryScenario scenario, Dependencies dependencies)
        {
            if (scenario == CanaryScenario.None || !Enum.IsDefined(typeof(CanaryScenario), scenario) || dependencies == null ||
                dependencies.Discover == null || dependencies.WriteLog == null ||
                (IsLightingScenario(scenario) && dependencies.Writer == null) ||
                (IsFanScenario(scenario) && dependencies.FanController == null && dependencies.ApplyFan == null) ||
                (IsTask6Scenario(scenario) && !HasTask6Dependency(scenario, dependencies)))
            {
                return 2;
            }

            dependencies.LoggingFailed = false;
            var scenarioName = Name(scenario);
            if (!TryLog(dependencies, "canary-intent", "scenario=" + scenarioName, null))
            {
                return 1;
            }

            Output(dependencies, "Canary scenario: " + scenarioName);

            if (IsFanScenario(scenario))
            {
                return RunFanCycle(scenario, dependencies);
            }

            if (IsTask6Scenario(scenario))
            {
                return RunTask6Scenario(scenario, dependencies);
            }

            var zone = scenario == CanaryScenario.LightingRearCycle ? LightingZone.Rear : LightingZone.Keyboard;
            string gateReason;
            if (!TryGate(dependencies, zone, out gateReason))
            {
                Output(dependencies, "Canary blocked: " + gateReason);
                return 3;
            }

            if (scenario == CanaryScenario.LightingKeyboardCycle || scenario == CanaryScenario.LightingRearCycle)
            {
                return RunCycle(scenario, zone, dependencies);
            }

            var enabled = scenario == CanaryScenario.LightingIdleEnable;
            var result = RunStep(scenario, "idle", zone, dependencies, writer => writer.SetIdleTimeout(enabled));
            return result.Status == LightingWriteStatus.Confirmed && !dependencies.LoggingFailed ? 0 : 1;
        }

        private static int RunCycle(CanaryScenario scenario, LightingZone zone, Dependencies dependencies)
        {
            var bodySucceeded = true;
            var cycleBegun = true;
            try
            {
                var white = RunStep(scenario, "white-20", zone, dependencies, writer => writer.SetStaticWhite(zone, 20));
                bodySucceeded = white.Status == LightingWriteStatus.Confirmed;
                if (bodySucceeded)
                {
                    Delay(dependencies);
                }

                if (bodySucceeded)
                {
                    var off = RunStep(scenario, "off", zone, dependencies, writer => writer.SetOff(zone));
                    bodySucceeded = off.Status == LightingWriteStatus.Confirmed;
                    if (bodySucceeded)
                    {
                        Delay(dependencies);
                    }
                }
            }
            finally
            {
                if (cycleBegun)
                {
                    var final = RunStep(scenario, "final-white-20", zone, dependencies, writer => writer.SetStaticWhite(zone, 20));
                    bodySucceeded = bodySucceeded && final.Status == LightingWriteStatus.Confirmed;
                }
            }

            return bodySucceeded && !dependencies.LoggingFailed ? 0 : 1;
        }

        private static int RunFanCycle(CanaryScenario scenario, Dependencies dependencies)
        {
            var targetMode = FanMode.Normal;
            var needsObservation = false;
            var dynamicSnapshot = (FanTableSnapshot)null;
            switch (scenario)
            {
                case CanaryScenario.FanNormal:
                    targetMode = FanMode.Normal;
                    break;
                case CanaryScenario.FanQuietCycle:
                    targetMode = FanMode.Quiet;
                    needsObservation = true;
                    break;
                case CanaryScenario.FanGamingCycle:
                    targetMode = FanMode.Gaming;
                    needsObservation = true;
                    break;
                case CanaryScenario.FanTurboCycle:
                    targetMode = FanMode.Turbo;
                    needsObservation = true;
                    break;
                case CanaryScenario.FanDynamicCycle:
                    targetMode = FanMode.DynamicCustom;
                    needsObservation = true;
                    break;
                default:
                    return 2;
            }

            if (scenario == CanaryScenario.FanNormal)
            {
                string normalGateReason;
                if (!TryFanGate(dependencies, out normalGateReason, out var normalGateReasonNv))
                {
                    Output(dependencies, "Canary blocked: " + normalGateReason);
                    TryLogFanStep(dependencies, scenario, targetMode, new FanApplyResult(false, false, 0, normalGateReason));
                    return 3;
                }

                return RunFanStep(dependencies, scenario, FanMode.Normal, null, normalGateReasonNv) && !dependencies.LoggingFailed ? 0 : 1;
            }

            var targetSucceeded = false;
            var finalSucceeded = false;
            var targetAttempted = false;
            try
            {
                string gateReason;
                if (TryFanGate(dependencies, out gateReason, out var hasNv))
                {
                    if (targetMode == FanMode.DynamicCustom)
                    {
                        var imported = FanController.ConfirmStoredSnapshot(
                            dependencies.ReadFanTable,
                            dependencies.DisplayFanTable);
                        if (!imported.Confirmed)
                        {
                            Output(dependencies, "Canary blocked: " + (imported.Error ?? "fan-table confirmation failed"));
                            TryLogFanStep(dependencies, scenario, targetMode, new FanApplyResult(false, false, 0, imported.Error));
                        }
                        else
                        {
                            dynamicSnapshot = imported.Snapshot;
                            string targetGateReason;
                            if (!TryFanGate(dependencies, out targetGateReason, out var targetGateReasonNv))
                            {
                                Output(dependencies, "Canary blocked before Dynamic target: " + targetGateReason);
                                TryLogFanStep(dependencies, scenario, targetMode, new FanApplyResult(false, false, 0, targetGateReason));
                            }
                            else
                            {
                                targetAttempted = true;
                                targetSucceeded = RunFanStep(dependencies, scenario, targetMode, dynamicSnapshot, targetGateReasonNv);
                            }
                        }
                    }
                    else
                    {
                        targetAttempted = true;
                        targetSucceeded = RunFanStep(dependencies, scenario, targetMode, null, hasNv);
                    }

                    if (targetSucceeded && needsObservation)
                    {
                        ObserveFan(dependencies, scenario == CanaryScenario.FanTurboCycle
                            ? TimeSpan.FromMilliseconds(250)
                            : TimeSpan.FromSeconds(1));
                    }
                }
                else
                {
                    Output(dependencies, "Canary blocked: " + gateReason);
                    TryLogFanStep(dependencies, scenario, targetMode, new FanApplyResult(false, false, 0, gateReason));
                }
            }
            finally
            {
                if (targetAttempted)
                {
                    string finalGateReason;
                    if (TryFanGate(dependencies, out finalGateReason, out var finalGateReasonNv))
                    {
                        finalSucceeded = RunFanStep(dependencies, scenario, FanMode.Normal, null, finalGateReasonNv);
                    }
                    else
                    {
                        Output(dependencies, "Canary final Normal blocked: " + finalGateReason);
                        TryLogFanStep(dependencies, scenario, FanMode.Normal, new FanApplyResult(false, false, 0, finalGateReason));
                    }
                }
            }

            if (!targetAttempted)
            {
                return 3;
            }

            return targetSucceeded && finalSucceeded && !dependencies.LoggingFailed ? 0 : 1;
        }

        private static bool RunFanStep(
            Dependencies dependencies,
            CanaryScenario scenario,
            FanMode mode,
            FanTableSnapshot snapshot, bool hasNv)
        {
            FanApplyResult result;
            try
            {
                result = dependencies.ApplyFan != null
                    ? dependencies.ApplyFan(mode, snapshot)
                    : dependencies.FanController.ApplyAsync(mode, snapshot, hasNv).GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                result = new FanApplyResult(false, false, 0, exception.GetBaseException().Message);
            }

            if (result == null)
            {
                result = new FanApplyResult(false, false, 0, "fan controller returned no result");
            }

            TryLogFanStep(dependencies, scenario, mode, result);
            return result.Succeeded;
        }

        private static bool TryFanGate(Dependencies dependencies, out string reason, out bool hasNv)
        {
            hasNv = false;
            reason = null;
            DiscoverySnapshot snapshot;
            try
            {
                snapshot = dependencies.Discover();
            }
            catch
            {
                reason = "discovery failed";
                return false;
            }

            if (snapshot == null)
            {
                reason = "discovery unavailable";
                return false;
            }

            if (snapshot.Model != DeviceDiscovery.SupportedModel)
            {
                reason = "unsupported model";
                return false;
            }

            if (snapshot.Processes != ProcessProbeState.Clear)
            {
                reason = "GCC/OpenRGB/process probe conflict";
                return false;
            }

            var access = DeviceDiscovery.EvaluatePolicy(snapshot);
            hasNv = access.NvThermalAvailable;
            if (!access.FansWriteAvailable)
            {
                reason = "fan WMI policy unavailable";
                return false;
            }

            return true;
        }

        private static bool TryLogFanStep(
            Dependencies dependencies,
            CanaryScenario scenario,
            FanMode mode,
            FanApplyResult result)
        {
            var detail = "scenario=" + Name(scenario) + "; mode=" + mode + "; writesCompleted=" + result.WritesCompleted +
                "; anyWriteOccurred=" + result.AnyWriteOccurred + "; status=" + result.Status +
                "; error=" + (result.Error ?? "none");
            return TryLog(dependencies, "fan-canary-step", detail, null);
        }

        private static void ObserveFan(Dependencies dependencies, TimeSpan duration)
        {
            if (dependencies.Delay != null)
            {
                dependencies.Delay(duration);
            }
            else
            {
                Thread.Sleep(duration);
            }
        }

        private static bool IsLightingScenario(CanaryScenario scenario)
        {
            return scenario == CanaryScenario.LightingKeyboardCycle || scenario == CanaryScenario.LightingRearCycle ||
                scenario == CanaryScenario.LightingIdleEnable || scenario == CanaryScenario.LightingIdleDisable;
        }

        private static bool IsFanScenario(CanaryScenario scenario)
        {
            return scenario == CanaryScenario.FanNormal || scenario == CanaryScenario.FanQuietCycle ||
                scenario == CanaryScenario.FanGamingCycle || scenario == CanaryScenario.FanTurboCycle ||
                scenario == CanaryScenario.FanDynamicCycle;
        }

        private static bool IsTask6Scenario(CanaryScenario scenario)
        {
            return scenario == CanaryScenario.OverlayCycle || scenario == CanaryScenario.DynamicBoostCycle ||
                scenario == CanaryScenario.Charge100Cycle || scenario == CanaryScenario.Charge80Cycle ||
                scenario == CanaryScenario.Charge60Cycle || scenario == CanaryScenario.CpuDcCycle ||
                scenario == CanaryScenario.CpuTwoCycle || scenario == CanaryScenario.CpuThreeCycle ||
                scenario == CanaryScenario.CpuSixCycle;
        }

        private static bool HasTask6Dependency(CanaryScenario scenario, Dependencies dependencies)
        {
            if (scenario == CanaryScenario.OverlayCycle)
            {
                return dependencies.ApplyOverlay != null && dependencies.ConfirmOverlay != null;
            }

            if (scenario == CanaryScenario.DynamicBoostCycle)
            {
                return dependencies.ApplyDynamicBoost != null;
            }

            if (scenario == CanaryScenario.Charge100Cycle || scenario == CanaryScenario.Charge80Cycle ||
                scenario == CanaryScenario.Charge60Cycle)
            {
                return dependencies.ApplyCharge != null && dependencies.ReadChargePolicy != null;
            }

            return dependencies.ApplyCpu != null;
        }

        private static int RunTask6Scenario(CanaryScenario scenario, Dependencies dependencies)
        {
            if (scenario == CanaryScenario.OverlayCycle)
            {
                return RunOverlayCycle(dependencies);
            }

            if (scenario == CanaryScenario.DynamicBoostCycle)
            {
                return RunDynamicBoostCycle(dependencies);
            }

            if (scenario == CanaryScenario.Charge100Cycle || scenario == CanaryScenario.Charge80Cycle ||
                scenario == CanaryScenario.Charge60Cycle)
            {
                var target = scenario == CanaryScenario.Charge100Cycle ? ChargeLimit.Full :
                    (scenario == CanaryScenario.Charge80Cycle ? ChargeLimit.Balanced : ChargeLimit.Lifespan);
                return RunChargeCycle(target, dependencies);
            }

            var cpuTarget = scenario == CanaryScenario.CpuDcCycle ? "dc" :
                (scenario == CanaryScenario.CpuTwoCycle ? "two" :
                    (scenario == CanaryScenario.CpuThreeCycle ? "three" : "six"));
            return RunCpuCycle(cpuTarget, dependencies);
        }

        private static int RunOverlayCycle(Dependencies dependencies)
        {
            var sequence = new[]
            {
                PowerOverlayMode.Balanced,
                PowerOverlayMode.Performance,
                PowerOverlayMode.Balanced,
                PowerOverlayMode.Saver,
                PowerOverlayMode.Balanced
            };
            var targetStarted = false;
            for (var index = 0; index < sequence.Length; index++)
            {
                string reason;
                if (!TryTask6Gate(dependencies, true, Task6Block.Overlay, out reason))
                {
                    Output(dependencies, "Canary blocked: " + reason);
                    if (targetStarted)
                    {
                        TryLogTask6Failure(dependencies, CanaryScenario.OverlayCycle, false);
                    }
                    return targetStarted ? 1 : 3;
                }

                targetStarted = true;
                if (!dependencies.ApplyOverlay(sequence[index]) || !dependencies.ConfirmOverlay(sequence[index]))
                {
                    var safeReturn = TrySafeOverlayReturn(dependencies);
                    TryLogTask6Failure(dependencies, CanaryScenario.OverlayCycle, safeReturn);
                    return 1;
                }

                if (!TryLog(dependencies, "task6-step", "scenario=overlay-cycle; mode=" + sequence[index], null))
                {
                    TrySafeOverlayReturn(dependencies);
                    return 1;
                }
            }

            return dependencies.LoggingFailed ? 1 : 0;
        }

        private static int RunDynamicBoostCycle(Dependencies dependencies)
        {
            string fanReason;
            if (!EnsureSafeFansForTask6(dependencies, out fanReason))
            {
                Output(dependencies, "Canary blocked: " + fanReason);
                return 3;
            }

            var previousFanState = dependencies.HasConfirmedSafeFanState;
            dependencies.HasConfirmedSafeFanState = () => true;
            try
            {
                return RunDynamicBoostCycleCore(dependencies);
            }
            finally
            {
                dependencies.HasConfirmedSafeFanState = previousFanState;
            }
        }

        private static int RunDynamicBoostCycleCore(Dependencies dependencies)
        {
            var sequence = new[] { false, true, false };
            var targetStarted = false;
            for (var index = 0; index < sequence.Length; index++)
            {
                string reason;
                if (!TryTask6Gate(dependencies, true, Task6Block.DynamicBoost, out reason))
                {
                    Output(dependencies, "Canary blocked: " + reason);
                    if (targetStarted)
                    {
                        TryLogTask6Failure(dependencies, CanaryScenario.DynamicBoostCycle, false);
                    }
                    return targetStarted ? 1 : 3;
                }

                targetStarted = true;
                if (!dependencies.ApplyDynamicBoost(sequence[index]))
                {
                    var safeReturn = TrySafeDynamicBoostReturn(dependencies);
                    TryLogTask6Failure(dependencies, CanaryScenario.DynamicBoostCycle, safeReturn);
                    return 1;
                }

                if (!TryLog(dependencies, "task6-step", "scenario=dynamic-boost-cycle; enabled=" + sequence[index], null))
                {
                    TrySafeDynamicBoostReturn(dependencies);
                    return 1;
                }
            }

            return dependencies.LoggingFailed ? 1 : 0;
        }

        private static bool EnsureSafeFansForTask6(Dependencies dependencies, out string reason)
        {
            reason = null;
            if (dependencies.HasConfirmedSafeFanState != null && dependencies.HasConfirmedSafeFanState())
            {
                return true;
            }

            string gateReason;
            if (!TryFanGate(dependencies, out gateReason, out var hasNv))
            {
                reason = gateReason;
                return false;
            }

            if (dependencies.ApplyFan == null && dependencies.FanController == null)
            {
                reason = "confirmed safe fan state unavailable";
                return false;
            }

            var result = RunFanStep(dependencies, CanaryScenario.FanNormal, FanMode.Normal, null, hasNv);
            if (!result)
            {
                reason = "fan Normal failed";
                return false;
            }

            return true;
        }

        private static int RunChargeCycle(ChargeLimit target, Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, false, Task6Block.Charge, out reason))
            {
                Output(dependencies, "Canary blocked: " + reason);
                return 3;
            }

            if (!dependencies.ApplyCharge(target) || !ChargePolicyMatches(target, dependencies))
            {
                var safeReturn = target != ChargeLimit.Full && TrySafeChargeReturn(dependencies);
                TryLogTask6Failure(dependencies, ChargeScenario(target), safeReturn);
                return 1;
            }

            if (target != ChargeLimit.Full)
            {
                if (!TryTask6Gate(dependencies, false, Task6Block.Charge, out reason) ||
                    !dependencies.ApplyCharge(ChargeLimit.Full) || !ChargePolicyMatches(ChargeLimit.Full, dependencies))
                {
                    TryLogTask6Failure(dependencies, ChargeScenario(target), false);
                    return 1;
                }
            }

            return TryLog(dependencies, "task6-step", "scenario=charge; limit=" + target, null) && !dependencies.LoggingFailed ? 0 : 1;
        }

        private static int RunCpuCycle(string target, Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, true, Task6Block.Cpu, out reason))
            {
                Output(dependencies, "Canary blocked: " + reason);
                return 3;
            }

            if (!dependencies.ApplyCpu(target))
            {
                var safeReturn = !string.Equals(target, "dc", StringComparison.Ordinal) && TrySafeCpuReturn(dependencies);
                TryLogTask6Failure(dependencies, CpuScenario(target), safeReturn);
                return 1;
            }

            if (!string.Equals(target, "dc", StringComparison.Ordinal))
            {
                if (!TryTask6Gate(dependencies, true, Task6Block.Cpu, out reason) || !dependencies.ApplyCpu("dc"))
                {
                    TryLogTask6Failure(dependencies, CpuScenario(target), false);
                    return 1;
                }
            }

            return TryLog(dependencies, "task6-step", "scenario=cpu; target=" + target, null) && !dependencies.LoggingFailed ? 0 : 1;
        }

        private enum Task6Block
        {
            Overlay,
            DynamicBoost,
            Charge,
            Cpu
        }

        private static bool TryTask6Gate(Dependencies dependencies, bool requireSafeFan, Task6Block block, out string reason)
        {
            reason = null;
            DiscoverySnapshot snapshot;
            try
            {
                snapshot = dependencies.Discover();
            }
            catch
            {
                reason = "discovery failed";
                return false;
            }

            if (snapshot == null)
            {
                reason = "discovery unavailable";
                return false;
            }

            if (!string.Equals(snapshot.Model, DeviceDiscovery.SupportedModel, StringComparison.Ordinal))
            {
                reason = "unsupported model";
                return false;
            }

            if (snapshot.Processes != ProcessProbeState.Clear)
            {
                reason = "GCC/OpenRGB/process probe conflict";
                return false;
            }

            if (requireSafeFan && (dependencies.HasConfirmedSafeFanState == null || !dependencies.HasConfirmedSafeFanState()))
            {
                reason = "confirmed safe fan state unavailable";
                return false;
            }

            var policy = DeviceDiscovery.EvaluatePolicy(snapshot);
            if (block == Task6Block.DynamicBoost && !policy.DynamicBoostWriteAvailable)
            {
                reason = "Dynamic Boost WMI policy unavailable";
                return false;
            }

            if (block == Task6Block.Charge && (!policy.ChargeWriteAvailable || !policy.ChargeReadBackAvailable))
            {
                reason = "charge WMI policy/read-back unavailable";
                return false;
            }

            if (block == Task6Block.Cpu && !policy.CpuApplyAvailable)
            {
                reason = "CPUOC policy unavailable";
                return false;
            }

            return true;
        }

        private static bool TrySafeOverlayReturn(Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, true, Task6Block.Overlay, out reason))
            {
                return false;
            }

            try
            {
                return dependencies.ApplyOverlay(PowerOverlayMode.Balanced) &&
                    dependencies.ConfirmOverlay(PowerOverlayMode.Balanced);
            }
            catch
            {
                return false;
            }
        }

        private static bool TrySafeDynamicBoostReturn(Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, true, Task6Block.DynamicBoost, out reason))
            {
                return false;
            }

            try
            {
                return dependencies.ApplyDynamicBoost(false);
            }
            catch
            {
                return false;
            }
        }

        private static bool TrySafeChargeReturn(Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, false, Task6Block.Charge, out reason))
            {
                return false;
            }

            try
            {
                return dependencies.ApplyCharge(ChargeLimit.Full) &&
                    ChargePolicyMatches(ChargeLimit.Full, dependencies);
            }
            catch
            {
                return false;
            }
        }

        private static bool ChargePolicyMatches(ChargeLimit limit, Dependencies dependencies)
        {
            try
            {
                var state = dependencies.ReadChargePolicy();
                return limit == ChargeLimit.Full
                    ? state == ChargePolicyState.Full
                    : state == ChargePolicyState.Limited;
            }
            catch
            {
                return false;
            }
        }

        private static bool TrySafeCpuReturn(Dependencies dependencies)
        {
            string reason;
            if (!TryTask6Gate(dependencies, true, Task6Block.Cpu, out reason))
            {
                return false;
            }

            try
            {
                return dependencies.ApplyCpu("dc");
            }
            catch
            {
                return false;
            }
        }

        private static void TryLogTask6Failure(Dependencies dependencies, CanaryScenario scenario, bool safeReturn)
        {
            TryLog(
                dependencies,
                "task6-step",
                "scenario=" + Name(scenario) + "; status=Unknown; safeReturn=" +
                    (safeReturn ? "Confirmed" : "Unknown"),
                null);
        }

        private static CanaryScenario ChargeScenario(ChargeLimit limit)
        {
            return limit == ChargeLimit.Full ? CanaryScenario.Charge100Cycle :
                (limit == ChargeLimit.Balanced ? CanaryScenario.Charge80Cycle : CanaryScenario.Charge60Cycle);
        }

        private static CanaryScenario CpuScenario(string target)
        {
            return string.Equals(target, "dc", StringComparison.Ordinal) ? CanaryScenario.CpuDcCycle :
                (string.Equals(target, "two", StringComparison.Ordinal) ? CanaryScenario.CpuTwoCycle :
                    (string.Equals(target, "three", StringComparison.Ordinal) ? CanaryScenario.CpuThreeCycle : CanaryScenario.CpuSixCycle));
        }

        private static LightingWriteResult RunStep(
            CanaryScenario scenario,
            string step,
            LightingZone zone,
            Dependencies dependencies,
            Func<LightingWriter, LightingWriteResult> operation)
        {
            string gateReason;
            if (!TryGate(dependencies, zone, out gateReason))
            {
                var rejected = new LightingWriteResult(LightingWriteStatus.Rejected, 0, null);
                TryLogStep(dependencies, scenario, step, zone, rejected);
                Output(dependencies, "Canary step blocked: " + gateReason);
                return rejected;
            }

            var started = DateTime.UtcNow;
            LightingWriteResult result;
            try
            {
                result = operation(dependencies.Writer);
            }
            catch
            {
                result = new LightingWriteResult(LightingWriteStatus.Unknown, 0, null);
            }

            TryLogStep(dependencies, scenario, step, zone, result, DateTime.UtcNow - started);
            return result;
        }

        private static bool TryGate(Dependencies dependencies, LightingZone zone, out string reason)
        {
            reason = null;
            DiscoverySnapshot snapshot;
            try
            {
                snapshot = dependencies.Discover();
            }
            catch
            {
                reason = "discovery failed";
                return false;
            }

            if (snapshot == null || snapshot.Model != DeviceDiscovery.SupportedModel ||
                snapshot.Processes != ProcessProbeState.Clear)
            {
                reason = snapshot == null ? "discovery unavailable" :
                    (snapshot.Model != DeviceDiscovery.SupportedModel ? "unsupported model" : "GCC/OpenRGB/process probe conflict");
                return false;
            }

            var policy = DeviceDiscovery.EvaluatePolicy(snapshot);
            var candidates = zone == LightingZone.Keyboard ? snapshot.KeyboardCandidates : snapshot.RearCandidates;
            var complete = zone == LightingZone.Keyboard ? snapshot.KeyboardEnumerationComplete : snapshot.RearEnumerationComplete;
            if (!complete)
            {
                reason = "incomplete HID enumeration";
                return false;
            }

            var matching = 0;
            HidCandidate found = null;
            foreach (var candidate in candidates ?? new System.Collections.Generic.List<HidCandidate>())
            {
                if (candidate != null && IsFingerprintMatch(candidate, zone))
                {
                    matching++;
                    found = candidate;
                }
            }

            if (matching != 1 || !LightingController.IsApprovedCandidate(found, zone))
            {
                reason = matching == 0 ? "target HID collection unavailable" : "target HID collection is ambiguous or has no path";
                return false;
            }

            var available = zone == LightingZone.Keyboard ? policy.KeyboardWriteAvailable : policy.RearWriteAvailable;
            if (!available)
            {
                reason = "target lighting policy unavailable";
            }

            return available;
        }

        private static bool IsFingerprintMatch(HidCandidate candidate, LightingZone zone)
        {
            var fingerprint = zone == LightingZone.Keyboard ? LightingController.KeyboardFingerprint : LightingController.RearFingerprint;
            return candidate.VendorId == fingerprint.VendorId && candidate.ProductId == fingerprint.ProductId &&
                candidate.UsagePage == fingerprint.UsagePage && candidate.Usage == fingerprint.Usage &&
                candidate.FeatureReportByteLength == fingerprint.FeatureReportByteLength;
        }

        private static void Delay(Dependencies dependencies)
        {
            if (dependencies.Delay != null)
            {
                dependencies.Delay(TimeSpan.FromSeconds(1));
            }
            else
            {
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }
        }

        private static bool TryLogStep(
            Dependencies dependencies,
            CanaryScenario scenario,
            string step,
            LightingZone zone,
            LightingWriteResult result,
            TimeSpan? duration = null)
        {
            var fingerprint = zone == LightingZone.Keyboard ? LightingController.KeyboardFingerprint : LightingController.RearFingerprint;
            var command = step == "idle" ? "0A" : "08";
            var detail = "scenario=" + Name(scenario) + "; step=" + step + "; vid=" + fingerprint.VendorId.ToString("X4") +
                "; pid=" + fingerprint.ProductId.ToString("X4") + "; reportId=00; command=" + command +
                "; reportLength=9; durationMs=" + (duration ?? TimeSpan.Zero).TotalMilliseconds.ToString("0") +
                "; status=" + result.Status + "; attempts=" + result.Attempts + "; error=" + (result.ErrorCode.HasValue ? result.ErrorCode.Value.ToString() : "none");
            return TryLog(dependencies, "canary-step", detail, result.ErrorCode, duration);
        }

        private static bool TryLog(Dependencies dependencies, string operation, string detail, int? errorCode, TimeSpan? duration = null)
        {
            try
            {
                var success = dependencies.WriteLog(operation, detail, duration ?? TimeSpan.Zero, errorCode) == null;
                if (!success)
                {
                    dependencies.LoggingFailed = true;
                }

                return success;
            }
            catch
            {
                dependencies.LoggingFailed = true;
                return false;
            }
        }

        private static void Output(Dependencies dependencies, string message)
        {
            if (dependencies.Output != null)
            {
                dependencies.Output(message);
            }
        }
    }
}
