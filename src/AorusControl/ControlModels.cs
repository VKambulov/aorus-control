using System;
using System.Collections.Generic;

namespace AorusControl
{
    internal enum SystemProfile
    {
        Creator = 0,
        Turbo = 1,
        Gaming = 2,
        Meeting = 3,
        QuietSaving = 4
    }

    internal enum FanMode
    {
        Normal = 0,
        Gaming = 1,
        Quiet = 2,
        Turbo = 3,
        DynamicCustom = 4
    }

    internal enum PowerOverlayMode
    {
        Balanced = 0,
        Performance = 1,
        Saver = 2
    }

    internal enum PowerPlanMode
    {
        PowerSaver = 0,
        Balanced = 1,
        HighPerformance = 2,
        UltimatePerformance = 3
    }

    internal enum ChargeLimit
    {
        Full = 100,
        Balanced = 80,
        Lifespan = 60
    }

    internal enum ApplyState
    {
        Unknown = 0,
        Applying = 1,
        Confirmed = 2,
        Partial = 3
    }

    internal enum LightingZone
    {
        Keyboard = 0,
        Rear = 1
    }

    internal sealed class ProfileDefinition
    {
        internal ProfileDefinition(
            SystemProfile profile,
            string cpuTarget,
            PowerOverlayMode powerOverlay,
            bool dynamicBoostEnabled)
        {
            Profile = profile;
            CpuTarget = cpuTarget;
            PowerOverlay = powerOverlay;
            DynamicBoostEnabled = dynamicBoostEnabled;
        }

        internal SystemProfile Profile { get; private set; }

        internal string CpuTarget { get; private set; }

        internal PowerOverlayMode PowerOverlay { get; private set; }

        internal bool DynamicBoostEnabled { get; private set; }

        internal static ProfileDefinition For(SystemProfile profile, bool dynamicBoostEnabled)
        {
            switch (profile)
            {
                case SystemProfile.Creator:
                    return new ProfileDefinition(profile, "six", PowerOverlayMode.Balanced, false);
                case SystemProfile.Turbo:
                    return new ProfileDefinition(profile, "six", PowerOverlayMode.Performance, true);
                case SystemProfile.Gaming:
                    return new ProfileDefinition(profile, dynamicBoostEnabled ? "three" : "two", PowerOverlayMode.Balanced, dynamicBoostEnabled);
                case SystemProfile.Meeting:
                    return new ProfileDefinition(profile, "dc", PowerOverlayMode.Balanced, false);
                case SystemProfile.QuietSaving:
                    return new ProfileDefinition(profile, "dc", PowerOverlayMode.Saver, false);
                default:
                    throw new ArgumentOutOfRangeException("profile");
            }
        }

        internal static ProfileDefinition ForDefault(SystemProfile profile)
        {
            return For(profile, profile == SystemProfile.Gaming);
        }
    }

    internal struct FanPoint
    {
        internal FanPoint(byte temperature, byte pwm)
        {
            Temperature = temperature;
            Pwm = pwm;
        }

        internal byte Temperature { get; private set; }

        internal byte Pwm { get; private set; }
    }

    internal sealed class FanTableSnapshot
    {
        internal const int ByteLength = 30;
        internal const int PointCount = 15;
        internal const byte MaxPwm = 229;

        private readonly byte[] _bytes;
        private readonly FanPoint[] _points;

        private FanTableSnapshot(byte[] bytes, FanPoint[] points)
        {
            _bytes = bytes;
            _points = points;
        }

        internal byte[] Bytes
        {
            get { return (byte[])_bytes.Clone(); }
        }

        internal IReadOnlyList<FanPoint> Points
        {
            get { return new List<FanPoint>(_points); }
        }

        internal static bool TryCreate(byte[] input, out FanTableSnapshot snapshot, out string error)
        {
            snapshot = null;
            error = null;

            if (input == null)
            {
                error = "Fan table is missing.";
                return false;
            }

            if (input.Length != ByteLength)
            {
                error = "Fan table must contain exactly 30 bytes.";
                return false;
            }

            var bytes = (byte[])input.Clone();
            var points = new FanPoint[PointCount];
            var hasNonZeroPair = false;
            var previousTemperature = (byte)0;
            var previousPwm = (byte)0;

            for (var index = 0; index < PointCount; index++)
            {
                var temperature = bytes[index * 2];
                var pwm = bytes[index * 2 + 1];

                if (pwm > MaxPwm)
                {
                    error = "Fan PWM cannot exceed 229.";
                    return false;
                }

                if (index > 0 && temperature < previousTemperature)
                {
                    error = "Fan temperatures must be nondecreasing.";
                    return false;
                }

                if (index > 0 && pwm < previousPwm)
                {
                    error = "Fan PWM values must be nondecreasing.";
                    return false;
                }

                if (temperature != 0 || pwm != 0)
                {
                    hasNonZeroPair = true;
                }

                points[index] = new FanPoint(temperature, pwm);
                previousTemperature = temperature;
                previousPwm = pwm;
            }

            if (!hasNonZeroPair)
            {
                error = "Fan table must contain at least one non-zero pair.";
                return false;
            }

            snapshot = new FanTableSnapshot(bytes, points);
            return true;
        }

    }

    internal sealed class AppSettings
    {
        private byte[] _fanTableBytes;
        private FanTableSnapshot _fanTable;

        internal AppSettings()
        {
            FormatVersion = SettingsStore.CurrentFormatVersion;
            Profile = SystemProfile.Creator;
            FanMode = AorusControl.FanMode.Normal;
            PowerOverlay = PowerOverlayMode.Balanced;
            PowerPlan = null;
            DynamicBoost = false;
            ChargeLimit = AorusControl.ChargeLimit.Full;
            KeyboardEnabled = false;
            KeyboardBrightness = 0;
            RearLightEnabled = false;
            RearBrightness = 0;
            KeyboardIdleOffEnabled = false;
            StartWithWindows = false;
            RestoreAfterSleep = false;
            LaunchThrottleStopOnStart = false;
            FanProfiles = new List<FanProfile>();
        }

        internal int FormatVersion { get; set; }

        internal SystemProfile Profile { get; set; }

        internal AorusControl.FanMode FanMode { get; set; }

        internal PowerOverlayMode PowerOverlay { get; set; }

        internal PowerPlanMode? PowerPlan { get; set; }

        internal bool DynamicBoost { get; set; }

        internal AorusControl.ChargeLimit ChargeLimit { get; set; }

        internal bool KeyboardEnabled { get; set; }

        internal int KeyboardBrightness { get; set; }

        internal bool RearLightEnabled { get; set; }

        internal int RearBrightness { get; set; }

        internal bool KeyboardIdleOffEnabled { get; set; }

        internal bool StartWithWindows { get; set; }

        internal bool RestoreAfterSleep { get; set; }
        internal PowerProfiles Profiles { get; set; }
        // Before source presets, the XML flag was ignored and resume always restored.
        internal bool ResumeEnabled { get { return Profiles == null || RestoreAfterSleep; } }

        internal bool LaunchThrottleStopOnStart { get; set; }

        internal string ThrottleStopPath { get; set; }

        internal List<FanProfile> FanProfiles { get; set; }

        internal string ActiveFanProfileId { get; set; }

        internal byte[] FanTableBytes
        {
            get { return _fanTableBytes == null ? null : (byte[])_fanTableBytes.Clone(); }
            set
            {
                _fanTableBytes = value == null ? null : (byte[])value.Clone();
                _fanTable = null;
            }
        }

        internal FanTableSnapshot FanTable
        {
            get
            {
                if (_fanTable == null && _fanTableBytes != null)
                {
                    string error;
                    FanTableSnapshot.TryCreate(_fanTableBytes, out _fanTable, out error);
                }

                return _fanTable;
            }
            set
            {
                _fanTable = value;
                _fanTableBytes = value == null ? null : value.Bytes;
            }
        }

        internal AppSettings Snapshot()
        {
            return (AppSettings)MemberwiseClone();
        }

        internal static AppSettings CreateDefaults()
        {
            return new AppSettings();
        }
    }

    internal sealed class BlockState<T>
    {
        internal BlockState()
        {
            State = ApplyState.Unknown;
        }

        internal T Desired { get; set; }

        internal T Applying { get; set; }

        internal T Confirmed { get; set; }

        internal bool HasApplying { get; set; }

        internal bool HasConfirmed { get; set; }

        internal string LastError { get; set; }

        internal bool LastWriteOccurred { get; set; }

        internal ApplyState State { get; set; }
    }

    internal sealed class OperationResult
    {
        internal OperationResult(bool succeeded, bool anyWriteOccurred, string error)
        {
            Succeeded = succeeded;
            AnyWriteOccurred = anyWriteOccurred;
            Error = error;
        }

        internal bool Succeeded { get; private set; }

        internal bool AnyWriteOccurred { get; private set; }

        internal string Error { get; private set; }
    }

    internal sealed class LightingSetting
    {
        internal LightingSetting(bool enabled, int brightness)
        {
            Enabled = enabled;
            Brightness = brightness;
        }

        internal bool Enabled { get; private set; }

        internal int Brightness { get; private set; }
    }

    internal sealed class FanApplyResult
    {
        internal FanApplyResult(bool succeeded, bool anyWriteOccurred, int writesCompleted, string error)
        {
            Succeeded = succeeded;
            AnyWriteOccurred = anyWriteOccurred;
            WritesCompleted = writesCompleted;
            Error = error;
            Status = succeeded
                ? ApplyState.Confirmed
                : (anyWriteOccurred ? ApplyState.Partial : ApplyState.Unknown);
        }

        internal bool Succeeded { get; private set; }

        internal bool AnyWriteOccurred { get; private set; }

        internal int WritesCompleted { get; private set; }

        internal string Error { get; private set; }

        internal ApplyState Status { get; private set; }
    }

    internal sealed class FanImportResult
    {
        internal FanImportResult(bool confirmed, FanTableSnapshot snapshot, string error)
        {
            Confirmed = confirmed;
            Snapshot = snapshot;
            Error = error;
        }

        internal bool Confirmed { get; private set; }

        internal FanTableSnapshot Snapshot { get; private set; }

        internal string Error { get; private set; }
    }
}
