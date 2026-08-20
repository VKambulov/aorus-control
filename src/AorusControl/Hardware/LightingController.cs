using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace AorusControl.Hardware
{
    internal static class LightingController
    {
        // Observed by Task 3 read-only diagnostics; hardware behavior remains unproven until a separate canary.
        internal static readonly HidFingerprint KeyboardFingerprint = new HidFingerprint(0x0414, 0x7A3F, 0xFF01, 1, 9);
        internal static readonly HidFingerprint RearFingerprint = new HidFingerprint(0x0414, 0x7A42, 0xFF01, 1, 9);

        private const int HidpStatusSuccess = 0x00110000;

        internal static byte[] BuildStaticWhiteReport(LightingZone zone, int brightnessPercent)
        {
            var wireZone = GetWireZone(zone);
            ValidateBrightness(brightnessPercent);
            var report = new byte[] { 0x00, 0x08, 0x00, 0x01, wireZone, (byte)(brightnessPercent / 2), 0x07, 0x01, 0x00 };
            AddChecksum(report);
            return report;
        }

        internal static byte[] BuildOffReport(LightingZone zone)
        {
            var wireZone = GetWireZone(zone);
            var report = new byte[] { 0x00, 0x08, 0x00, 0x01, wireZone, 0x00, 0x07, 0xFF, 0x00 };
            AddChecksum(report);
            return report;
        }

        internal static byte[] BuildIdleTimeoutReport(bool enabled)
        {
            var report = new byte[] { 0x00, 0x0A, enabled ? (byte)0x00 : (byte)0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            AddChecksum(report);
            return report;
        }

        internal static bool IsApprovedCandidate(HidCandidate candidate, LightingZone zone)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.Path))
            {
                return false;
            }

            var fingerprint = GetFingerprint(zone);
            return candidate.VendorId == fingerprint.VendorId && candidate.ProductId == fingerprint.ProductId &&
                candidate.UsagePage == fingerprint.UsagePage && candidate.Usage == fingerprint.Usage &&
                candidate.FeatureReportByteLength == fingerprint.FeatureReportByteLength;
        }

        private static HidFingerprint GetFingerprint(LightingZone zone)
        {
            switch (zone)
            {
                case LightingZone.Keyboard:
                    return KeyboardFingerprint;
                case LightingZone.Rear:
                    return RearFingerprint;
                default:
                    throw new ArgumentException("Unsupported lighting zone.", "zone");
            }
        }

        private static byte GetWireZone(LightingZone zone)
        {
            switch (zone)
            {
                case LightingZone.Keyboard:
                    return 0x01;
                case LightingZone.Rear:
                    return 0x05;
                default:
                    throw new ArgumentException("Unsupported lighting zone.", "zone");
            }
        }

        private static void ValidateBrightness(int brightnessPercent)
        {
            if (brightnessPercent < 0 || brightnessPercent > 100 || brightnessPercent % 10 != 0)
            {
                throw new ArgumentException("Brightness must be between 0 and 100 in 10% steps.", "brightnessPercent");
            }
        }

        private static void AddChecksum(byte[] report)
        {
            var sum = 0;
            for (var index = 1; index <= 7; index++)
            {
                sum = (sum + report[index]) & 0xFF;
            }

            report[8] = (byte)(0xFF - sum);
        }

        internal static List<HidCandidate> EnumerateCandidates(ushort vendorId, ushort productId, IList<string> errors, out bool complete)
        {
            var candidates = new List<HidCandidate>();
            complete = false;
            var hadError = false;
            var reachedEnd = false;
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            var infoSet = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x00000002 | 0x00000010);
            if (infoSet == new IntPtr(-1))
            {
                errors.Add("HID SetupAPI: " + Marshal.GetLastWin32Error());
                return candidates;
            }

            try
            {
                for (var index = 0; ; index++)
                {
                    var deviceInterface = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref hidGuid, index, ref deviceInterface))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error != 259)
                        {
                            errors.Add("HID enumeration: " + error);
                            hadError = true;
                        }
                        else
                        {
                            reachedEnd = true;
                        }

                        break;
                    }

                    int requiredSize;
                    SetupDiGetDeviceInterfaceDetail(infoSet, ref deviceInterface, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize <= 0)
                    {
                        errors.Add("HID detail size: " + Marshal.GetLastWin32Error());
                        hadError = true;
                        continue;
                    }

                    var detail = Marshal.AllocHGlobal(requiredSize);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(infoSet, ref deviceInterface, detail, requiredSize, out requiredSize, IntPtr.Zero))
                        {
                            errors.Add("HID detail: " + Marshal.GetLastWin32Error());
                            hadError = true;
                            continue;
                        }

                        var path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (!ProbePath(path, vendorId, productId, candidates, errors))
                        {
                            hadError = true;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                if (!SetupDiDestroyDeviceInfoList(infoSet))
                {
                    hadError = true;
                    errors.Add("HID SetupAPI cleanup: " + Marshal.GetLastWin32Error());
                }
            }

            complete = reachedEnd && !hadError;

            return candidates;
        }

        private static bool ProbePath(string path, ushort vendorId, ushort productId, ICollection<HidCandidate> candidates, ICollection<string> errors)
        {
            using (SafeFileHandle handle = CreateFile(path, 0, 0x00000003, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    errors.Add("HID open: " + Marshal.GetLastWin32Error());
                    return false;
                }

                var attributes = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                if (!HidD_GetAttributes(handle, ref attributes))
                {
                    errors.Add("HID attributes: " + Marshal.GetLastWin32Error());
                    return false;
                }

                if (attributes.VendorID != vendorId || attributes.ProductID != productId)
                {
                    return true;
                }

                IntPtr preparsedData;
                if (!HidD_GetPreparsedData(handle, out preparsedData))
                {
                    errors.Add("HID caps: " + Marshal.GetLastWin32Error());
                    return false;
                }

                var capsSucceeded = false;
                var cleanupSucceeded = true;
                try
                {
                    HIDP_CAPS caps;
                    var capsStatus = HidP_GetCaps(preparsedData, out caps);
                    if (capsStatus != HidpStatusSuccess)
                    {
                        errors.Add("HID caps status: 0x" + capsStatus.ToString("X8") + ".");
                    }
                    else
                    {
                        candidates.Add(new HidCandidate(attributes.VendorID, attributes.ProductID, caps.UsagePage, caps.Usage, caps.FeatureReportByteLength, path));
                        capsSucceeded = true;
                    }
                }
                finally
                {
                    if (!HidD_FreePreparsedData(preparsedData))
                    {
                        errors.Add("HID caps cleanup failed.");
                        cleanupSucceeded = false;
                    }
                }

                return capsSucceeded && cleanupSucceeded;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            internal int cbSize;
            internal Guid InterfaceClassGuid;
            internal int Flags;
            internal IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            internal int Size;
            internal ushort VendorID;
            internal ushort ProductID;
            internal ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            internal ushort Usage;
            internal ushort UsagePage;
            internal ushort InputReportByteLength;
            internal ushort OutputReportByteLength;
            internal ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] internal ushort[] Reserved;
            internal ushort NumberLinkCollectionNodes;
            internal ushort NumberInputButtonCaps;
            internal ushort NumberInputValueCaps;
            internal ushort NumberInputDataIndices;
            internal ushort NumberOutputButtonCaps;
            internal ushort NumberOutputValueCaps;
            internal ushort NumberOutputDataIndices;
            internal ushort NumberFeatureButtonCaps;
            internal ushort NumberFeatureValueCaps;
            internal ushort NumberFeatureDataIndices;
        }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr detailData, int detailDataSize, out int requiredSize, IntPtr deviceInfoData);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HIDD_ATTRIBUTES attributes);
        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr preparsedData);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS caps);

        private static Task<LightingNativeResult> WriteFeatureAsync(HidCandidate candidate, byte[] report)
        {
            var copy = (byte[])report.Clone();
            return Task.Run(() =>
            {
                using (var handle = CreateFile(candidate.Path, 0x40000000U, 0x00000003U, IntPtr.Zero, 3U, 0U, IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                    {
                        return LightingNativeResult.FailureBeforeNative(Marshal.GetLastWin32Error());
                    }

                    if (HidD_SetFeature(handle, copy, (uint)copy.Length))
                    {
                        return LightingNativeResult.Success();
                    }

                    var errorCode = Marshal.GetLastWin32Error();
                    return LightingNativeResult.Failure(errorCode);
                }
            });
        }

        internal static LightingWriter CreateProductionWriter(Action<LightingZone, byte, int, LightingNativeResult> lateCompletion = null)
        {
            return new LightingWriter(
                ResolveProductionCandidate,
                WriteFeatureAsync,
                TimeSpan.FromSeconds(2),
                true,
                lateCompletion);
        }

        private static HidCandidate ResolveProductionCandidate(LightingZone zone)
        {
            var fingerprint = GetFingerprint(zone);
            var errors = new List<string>();
            bool complete;
            var candidates = EnumerateCandidates(fingerprint.VendorId, fingerprint.ProductId, errors, out complete);
            if (!complete)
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
                    if (found != null)
                    {
                        return null;
                    }

                    found = candidate;
                }
            }

            return IsApprovedCandidate(found, zone) ? found : null;
        }

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_SetFeature(
            SafeFileHandle handle,
            [In] byte[] report,
            uint reportLength);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
    }

}
