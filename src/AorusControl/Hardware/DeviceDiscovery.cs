using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using Microsoft.Win32;

namespace AorusControl.Hardware
{
    [Flags]
    internal enum ProcessProbeState
    {
        Clear = 0,
        GccRunning = 1,
        OpenRgbRunning = 2,
        Unknown = 4
    }

    internal sealed class HidFingerprint
    {
        internal HidFingerprint(ushort vendorId, ushort productId, ushort usagePage, ushort usage, ushort featureReportByteLength)
        {
            VendorId = vendorId;
            ProductId = productId;
            UsagePage = usagePage;
            Usage = usage;
            FeatureReportByteLength = featureReportByteLength;
        }

        internal ushort VendorId { get; private set; }
        internal ushort ProductId { get; private set; }
        internal ushort UsagePage { get; private set; }
        internal ushort Usage { get; private set; }
        internal ushort FeatureReportByteLength { get; private set; }
    }

    internal sealed class HidCandidate
    {
        internal HidCandidate(ushort vendorId, ushort productId, ushort usagePage, ushort usage, ushort featureReportByteLength, string path = null)
        {
            VendorId = vendorId;
            ProductId = productId;
            UsagePage = usagePage;
            Usage = usage;
            FeatureReportByteLength = featureReportByteLength;
            Path = path;
        }

        internal ushort VendorId { get; private set; }
        internal ushort ProductId { get; private set; }
        internal ushort UsagePage { get; private set; }
        internal ushort Usage { get; private set; }
        internal ushort FeatureReportByteLength { get; private set; }
        internal string Path { get; private set; }
    }

    internal sealed class DiscoverySnapshot
    {
        internal DiscoverySnapshot()
        {
            WmiSetMethods = new HashSet<string>(StringComparer.Ordinal);
            WmiGetMethods = new HashSet<string>(StringComparer.Ordinal);
            KeyboardCandidates = new List<HidCandidate>();
            RearCandidates = new List<HidCandidate>();
            Errors = new List<string>();
            Processes = ProcessProbeState.Unknown;
            CpuOc = CpuOcProbeResult.Unsupported("CPUOC was not probed.");
        }

        internal string Model { get; set; }
        internal string BiosVersion { get; set; }
        internal bool WmiSetClassAvailable { get; set; }
        internal bool WmiSetInstanceAvailable { get; set; }
        internal bool WmiGetClassAvailable { get; set; }
        internal bool WmiGetInstanceAvailable { get; set; }
        internal ISet<string> WmiSetMethods { get; set; }
        internal ISet<string> WmiGetMethods { get; set; }
        internal List<HidCandidate> KeyboardCandidates { get; set; }
        internal List<HidCandidate> RearCandidates { get; set; }
        internal bool KeyboardEnumerationComplete { get; set; }
        internal bool RearEnumerationComplete { get; set; }
        internal CpuOcProbeResult CpuOc { get; set; }
        internal ProcessProbeState Processes { get; set; }
        internal FanTableSnapshot FanTableCandidate { get; set; }
        internal string FanTableError { get; set; }
        internal List<string> Errors { get; private set; }
    }

    internal sealed class DiscoveryPolicy
    {
        internal bool ModelSupported { get; set; }
        internal bool DiagnosticsAvailable { get; set; }
        internal bool FansWriteAvailable { get; set; }
        internal bool NvThermalAvailable { get; set; }
        internal bool ChargeWriteAvailable { get; set; }
        internal bool DynamicBoostWriteAvailable { get; set; }
        internal bool WmiReadBackAvailable { get; set; }
        internal bool ChargeReadBackAvailable { get; set; }
        internal bool KeyboardWriteAvailable { get; set; }
        internal bool RearWriteAvailable { get; set; }
        internal bool CpuApplyAvailable { get; set; }
        internal bool AnyVendorWriteAvailable { get; set; }
    }

    internal static class DeviceDiscovery
    {
        internal const string SupportedModel = "AORUS 15X ASF";
        internal const string GccSubKey = @"SOFTWARE\GCC";
        internal const string CustomFanTableValueName = "CustomFanTable";

        private static readonly string[] FanMethods =
        {
            "SetFixedFanStatus", "SetStepFanStatus", "SetAutoFanStatus", "SetFixedFanSpeed", "SetGPUFanDuty", "SetFanIndexValue"
        };

        private static readonly string[] ChargeMethods = { "SetChargePolicy", "SetChargeStop" };
        private const string ChargeGetterMethod = "GetChargePolicy";

        internal static DiscoverySnapshot Collect()
        {
            return Collect(() => CollectFromSystem(true));
        }

        internal static DiscoverySnapshot CollectForControl()
        {
            return Collect(() => CollectFromSystem(false));
        }

        internal static DiscoverySnapshot Collect(Func<DiscoverySnapshot> readOnlyProbe)
        {
            if (readOnlyProbe == null)
            {
                throw new ArgumentNullException("readOnlyProbe");
            }

            return readOnlyProbe();
        }

        internal static FanTableSnapshot ReadFanTableCandidate()
        {
            var snapshot = new DiscoverySnapshot();
            ReadFanTableCandidate(snapshot);
            return snapshot.FanTableCandidate;
        }

        private static DiscoverySnapshot CollectFromSystem(bool includeFanTable)
        {
            var snapshot = new DiscoverySnapshot();
            ReadComputerMetadata(snapshot);
            ReadWmiMetadata(snapshot);
            bool keyboardComplete;
            snapshot.KeyboardCandidates.AddRange(LightingController.EnumerateCandidates(0x0414, 0x7A3F, snapshot.Errors, out keyboardComplete));
            snapshot.KeyboardEnumerationComplete = keyboardComplete;
            bool rearComplete;
            snapshot.RearCandidates.AddRange(LightingController.EnumerateCandidates(0x0414, 0x7A42, snapshot.Errors, out rearComplete));
            snapshot.RearEnumerationComplete = rearComplete;
            ReadProcessConflicts(snapshot);
            if (includeFanTable)
            {
                ReadFanTableCandidate(snapshot);
                snapshot.CpuOc = CpuProfileController.ProbeInstalledContract();
            }

            return snapshot;
        }

        internal static DiscoveryPolicy CheckControlAccess()
        {
            var snapshot = new DiscoverySnapshot();
            ReadComputerMetadata(snapshot);
            ReadWmiMetadata(snapshot);
            ReadProcessConflicts(snapshot);
            return EvaluatePolicy(snapshot);
        }

        internal static bool NoConflict()
        {
            var snapshot = new DiscoverySnapshot();
            ReadProcessConflicts(snapshot);
            return snapshot.Processes == ProcessProbeState.Clear;
        }

        internal static DiscoveryPolicy EvaluatePolicy(DiscoverySnapshot snapshot)
        {
            return EvaluatePolicy(snapshot, LightingController.KeyboardFingerprint, LightingController.RearFingerprint);
        }

        internal static DiscoveryPolicy EvaluatePolicy(DiscoverySnapshot snapshot, HidFingerprint keyboardFingerprint, HidFingerprint rearFingerprint)
        {
            snapshot = snapshot ?? new DiscoverySnapshot();
            var modelSupported = string.Equals(snapshot.Model, SupportedModel, StringComparison.Ordinal);
            var writesPermitted = modelSupported && snapshot.Processes == ProcessProbeState.Clear;
            var setAvailable = snapshot.WmiSetClassAvailable && snapshot.WmiSetInstanceAvailable;
            var methods = snapshot.WmiSetMethods ?? new HashSet<string>(StringComparer.Ordinal);
            var policy = new DiscoveryPolicy
            {
                ModelSupported = modelSupported,
                DiagnosticsAvailable = true,
                WmiReadBackAvailable = snapshot.WmiGetClassAvailable && snapshot.WmiGetInstanceAvailable,
                ChargeReadBackAvailable = snapshot.WmiGetClassAvailable && snapshot.WmiGetInstanceAvailable &&
                    (snapshot.WmiGetMethods ?? new HashSet<string>(StringComparer.Ordinal)).Contains(ChargeGetterMethod),
                NvThermalAvailable = writesPermitted && setAvailable && methods.Contains("SetNvThermalTarget"),
                FansWriteAvailable = writesPermitted && setAvailable && ContainsAll(methods, FanMethods),
                ChargeWriteAvailable = writesPermitted && setAvailable && ContainsAll(methods, ChargeMethods),
                DynamicBoostWriteAvailable = writesPermitted && setAvailable && methods.Contains("SetDynamicBoostStatus"),
                KeyboardWriteAvailable = writesPermitted && snapshot.KeyboardEnumerationComplete && FindSingleExactHidCandidate(snapshot.KeyboardCandidates, keyboardFingerprint) != null,
                RearWriteAvailable = writesPermitted && snapshot.RearEnumerationComplete && FindSingleExactHidCandidate(snapshot.RearCandidates, rearFingerprint) != null,
                CpuApplyAvailable = writesPermitted && snapshot.CpuOc != null && snapshot.CpuOc.AcceptedContract
            };
            policy.AnyVendorWriteAvailable = policy.FansWriteAvailable || policy.ChargeWriteAvailable || policy.DynamicBoostWriteAvailable ||
                policy.KeyboardWriteAvailable || policy.RearWriteAvailable || policy.CpuApplyAvailable;
            return policy;
        }

        internal static HidCandidate FindSingleExactHidCandidate(IEnumerable<HidCandidate> candidates, HidFingerprint fingerprint)
        {
            if (candidates == null || fingerprint == null)
            {
                return null;
            }

            HidCandidate found = null;
            foreach (var candidate in candidates)
            {
                if (candidate != null && candidate.VendorId == fingerprint.VendorId && candidate.ProductId == fingerprint.ProductId &&
                    candidate.UsagePage == fingerprint.UsagePage && candidate.Usage == fingerprint.Usage &&
                    candidate.FeatureReportByteLength == fingerprint.FeatureReportByteLength)
                {
                    if (found != null || string.IsNullOrWhiteSpace(candidate.Path))
                    {
                        return null;
                    }

                    found = candidate;
                }
            }

            return found;
        }

        internal static bool TryValidateFanTableCandidate(
            RegistryHive hive,
            string subKey,
            string valueName,
            RegistryValueKind kind,
            byte[] bytes,
            out FanTableSnapshot snapshot,
            out string error)
        {
            snapshot = null;
            if (hive != RegistryHive.CurrentUser || !string.Equals(subKey, GccSubKey, StringComparison.Ordinal) ||
                !string.Equals(valueName, CustomFanTableValueName, StringComparison.Ordinal) || kind != RegistryValueKind.Binary)
            {
                error = "The fan table candidate is not the approved GCC binary value.";
                return false;
            }

            return FanTableSnapshot.TryCreate(bytes == null ? null : (byte[])bytes.Clone(), out snapshot, out error);
        }

        internal static string BuildReport(DiscoverySnapshot snapshot)
        {
            var policy = EvaluatePolicy(snapshot);
            return string.Format(
                "Model: {0}\r\nBIOS: {1}\r\nWMI setter class/instance: {2}/{3}\r\nWMI getter class/instance: {4}/{5}\r\nWMI setter methods: {6}\r\nWMI getter methods: {7}\r\nKeyboard HID fingerprints: {8}\r\nRear HID fingerprints: {9}\r\nCPUOC: {10}\r\nProcesses: {11}\r\nFan table: {12}\r\nProbe errors: {13}\r\nHardware support: not canary-proven\r\nStatic eligibility (not canary-proven): {14}",
                snapshot.Model ?? "unavailable",
                snapshot.BiosVersion ?? "unavailable",
                snapshot.WmiSetClassAvailable,
                snapshot.WmiSetInstanceAvailable,
                snapshot.WmiGetClassAvailable,
                snapshot.WmiGetInstanceAvailable,
                snapshot.WmiSetMethods == null ? "" : string.Join(", ", snapshot.WmiSetMethods),
                snapshot.WmiGetMethods == null ? "" : string.Join(", ", snapshot.WmiGetMethods),
                DescribeCandidates(snapshot.KeyboardCandidates),
                DescribeCandidates(snapshot.RearCandidates),
                snapshot.CpuOc == null ? "unavailable" : (snapshot.CpuOc.AcceptedContract ? "accepted" : "rejected: " + snapshot.CpuOc.Error),
                snapshot.Processes,
                snapshot.FanTableCandidate == null ? (snapshot.FanTableError ?? "unavailable") : "valid 30-byte candidate",
                snapshot.Errors.Count == 0 ? "none" : string.Join(" | ", snapshot.Errors),
                policy.AnyVendorWriteAvailable);
        }

        internal static string BuildLogDetail(DiscoverySnapshot snapshot)
        {
            return "model=" + (snapshot.Model ?? "unavailable") + "; bios=" + (snapshot.BiosVersion ?? "unavailable") +
                "; wmiSetClass=" + snapshot.WmiSetClassAvailable + "; wmiSetInstance=" + snapshot.WmiSetInstanceAvailable +
                "; wmiSetMethods=" + (snapshot.WmiSetMethods == null ? "" : string.Join(",", snapshot.WmiSetMethods)) +
                "; wmiGetClass=" + snapshot.WmiGetClassAvailable + "; wmiGetInstance=" + snapshot.WmiGetInstanceAvailable +
                "; wmiGetMethods=" + (snapshot.WmiGetMethods == null ? "" : string.Join(",", snapshot.WmiGetMethods)) +
                "; keyboard=" + DescribeCandidates(snapshot.KeyboardCandidates) + "; rear=" + DescribeCandidates(snapshot.RearCandidates) +
                "; cpuoc=" + (snapshot.CpuOc != null && snapshot.CpuOc.AcceptedContract) +
                "; fanTable=" + (snapshot.FanTableCandidate == null ? "unavailable" : "valid") +
                "; probeErrorCount=" + snapshot.Errors.Count + "; process=" + snapshot.Processes;
        }

        private static bool ContainsAll(ISet<string> methods, IEnumerable<string> required)
        {
            foreach (var method in required)
            {
                if (!methods.Contains(method))
                {
                    return false;
                }
            }

            return true;
        }

        private static void ReadComputerMetadata(DiscoverySnapshot snapshot)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT Model FROM Win32_ComputerSystem"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject result in results)
                    {
                        snapshot.Model = result["Model"] as string;
                        result.Dispose();
                        break;
                    }
                }
            }
            catch (Exception exception)
            {
                snapshot.Errors.Add("Computer model: " + exception.GetBaseException().Message);
            }

            try
            {
                using (var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject result in results)
                    {
                        snapshot.BiosVersion = result["SMBIOSBIOSVersion"] as string;
                        result.Dispose();
                        break;
                    }
                }
            }
            catch (Exception exception)
            {
                snapshot.Errors.Add("BIOS: " + exception.GetBaseException().Message);
            }
        }

        private static void ReadWmiMetadata(DiscoverySnapshot snapshot)
        {
            var setter = GigabyteWmi.Probe(GigabyteWmi.SetClassName);
            snapshot.WmiSetClassAvailable = setter.ClassAvailable;
            snapshot.WmiSetInstanceAvailable = setter.InstanceAvailable;
            snapshot.WmiSetMethods = setter.Methods;
            if (setter.Error != null)
            {
                snapshot.Errors.Add("WMI setter: " + setter.Error);
            }

            var getter = GigabyteWmi.Probe(GigabyteWmi.GetClassName);
            snapshot.WmiGetClassAvailable = getter.ClassAvailable;
            snapshot.WmiGetInstanceAvailable = getter.InstanceAvailable;
            snapshot.WmiGetMethods = getter.Methods;
            if (getter.Error != null)
            {
                snapshot.Errors.Add("WMI getter: " + getter.Error);
            }
        }

        private static void ReadProcessConflicts(DiscoverySnapshot snapshot)
        {
            try
            {
                var gccRunning = false;
                var openRgbRunning = false;
                foreach (var process in Process.GetProcesses())
                {
                    using (process)
                    {
                        if (string.Equals(process.ProcessName, "GCC", StringComparison.OrdinalIgnoreCase))
                        {
                            gccRunning = true;
                        }
                        else if (string.Equals(process.ProcessName, "OpenRGB", StringComparison.OrdinalIgnoreCase))
                        {
                            openRgbRunning = true;
                        }
                    }
                }

                snapshot.Processes = (gccRunning ? ProcessProbeState.GccRunning : ProcessProbeState.Clear) |
                    (openRgbRunning ? ProcessProbeState.OpenRgbRunning : ProcessProbeState.Clear);
            }
            catch (Exception exception)
            {
                snapshot.Processes = ProcessProbeState.Unknown;
                snapshot.Errors.Add("Process probe: " + exception.GetBaseException().Message);
            }
        }

        private static void ReadFanTableCandidate(DiscoverySnapshot snapshot)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(GccSubKey, false))
                {
                    if (key == null || key.GetValueKind(CustomFanTableValueName) != RegistryValueKind.Binary)
                    {
                        snapshot.FanTableError = "GCC CustomFanTable binary value is unavailable.";
                        return;
                    }

                    var bytes = key.GetValue(CustomFanTableValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as byte[];
                    FanTableSnapshot candidate;
                    string error;
                    if (TryValidateFanTableCandidate(RegistryHive.CurrentUser, GccSubKey, CustomFanTableValueName, RegistryValueKind.Binary, bytes, out candidate, out error))
                    {
                        snapshot.FanTableCandidate = candidate;
                    }
                    else
                    {
                        snapshot.FanTableError = error;
                    }
                }
            }
            catch (Exception exception)
            {
                snapshot.FanTableError = exception.GetBaseException().Message;
            }
        }

        private static string DescribeCandidates(IEnumerable<HidCandidate> candidates)
        {
            var values = new List<string>();
            if (candidates != null)
            {
                foreach (var candidate in candidates)
                {
                    values.Add(string.Format("{0:X4}:{1:X4} usagePage={2} usage={3} featureLength={4}", candidate.VendorId, candidate.ProductId, candidate.UsagePage, candidate.Usage, candidate.FeatureReportByteLength));
                }
            }

            return values.Count == 0 ? "none" : string.Join("; ", values);
        }
    }
}
