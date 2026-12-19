using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace AorusControl
{
    [XmlRoot("AppSettings")]
    public sealed class PersistedSettingsDocument
    {
        public int? FormatVersion { get; set; }

        public string Profile { get; set; }

        public string FanMode { get; set; }

        public string PowerOverlay { get; set; }

        public string PowerPlan { get; set; }

        public bool? DynamicBoost { get; set; }

        public int? ChargeLimit { get; set; }

        public bool? KeyboardEnabled { get; set; }

        public int? KeyboardBrightness { get; set; }

        public bool? RearLightEnabled { get; set; }

        public int? RearBrightness { get; set; }

        public bool? KeyboardIdleOffEnabled { get; set; }

        public bool? StartWithWindows { get; set; }

        public bool? RestoreAfterSleep { get; set; }
        public PowerProfiles PowerProfiles { get; set; }

        public bool? LaunchThrottleStopOnStart { get; set; }

        public string ThrottleStopPath { get; set; }

        [XmlElement("FanTableBytes", DataType = "base64Binary")]
        public byte[] FanTableBytes { get; set; }

        public string ActiveFanProfileId { get; set; }

        [XmlArray("FanProfiles")]
        [XmlArrayItem("FanProfile")]
        public PersistedFanProfile[] FanProfiles { get; set; }
    }

    public sealed class PersistedFanProfile
    {
        public string Id { get; set; }

        public string Name { get; set; }

        [XmlElement("Bytes", DataType = "base64Binary")]
        public byte[] Bytes { get; set; }
    }

    internal sealed class SettingsFileError
    {
        internal SettingsFileError(string path, Exception exception)
        {
            Path = path;
            Message = exception.GetBaseException().Message;
            ExceptionType = exception.GetBaseException().GetType().FullName;
        }

        internal string Path { get; private set; }

        internal string Message { get; private set; }

        internal string ExceptionType { get; private set; }
    }

    internal sealed class SettingsLoadResult
    {
        internal SettingsLoadResult(
            AppSettings settings,
            SettingsFileError currentError,
            SettingsFileError previousError,
            bool usedPrevious,
            bool hasPersistedSettings)
        {
            Settings = settings;
            CurrentError = currentError;
            PreviousError = previousError;
            UsedPrevious = usedPrevious;
            HasPersistedSettings = hasPersistedSettings;
        }

        internal AppSettings Settings { get; private set; }

        internal SettingsFileError CurrentError { get; private set; }

        internal SettingsFileError PreviousError { get; private set; }

        internal bool UsedPrevious { get; private set; }

        internal bool HasPersistedSettings { get; private set; }
    }

    internal sealed class SettingsStore
    {
        internal const int CurrentFormatVersion = 1;

        private readonly XmlSerializer _serializer = new XmlSerializer(typeof(PersistedSettingsDocument));
        private readonly object _saveGate = new object();

        internal SettingsStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AorusControl"))
        {
        }

        internal SettingsStore(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                throw new ArgumentException("Settings directory is required.", "directoryPath");
            }

            DirectoryPath = Path.GetFullPath(directoryPath);
            CurrentPath = Path.Combine(DirectoryPath, "settings.xml");
            PreviousPath = Path.Combine(DirectoryPath, "settings.previous.xml");
            TempPath = Path.Combine(DirectoryPath, "settings.xml.tmp");
        }

        internal string DirectoryPath { get; private set; }

        internal string CurrentPath { get; private set; }

        internal string PreviousPath { get; private set; }

        internal string TempPath { get; private set; }

        internal void Save(AppSettings settings)
        {
            lock (_saveGate)
            {
                SaveCore(settings);
            }
        }

        private void SaveCore(AppSettings settings)
        {
            var document = ToDocument(settings);
            Directory.CreateDirectory(DirectoryPath);

            try
            {
                using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    _serializer.Serialize(stream, document);
                    stream.Flush(true);
                }

                ValidateDocument(ReadDocument(TempPath));

                if (File.Exists(CurrentPath))
                {
                    // A failed read must never rotate corrupt data over our last good backup.
                    var backup = PreviousPath;
                    try { ReadSettings(CurrentPath); }
                    catch (Exception)
                    {
                        backup = CurrentPath + ".corrupt-" + Guid.NewGuid().ToString("N");
                    }
                    File.Replace(TempPath, CurrentPath, backup);
                }
                else
                {
                    File.Move(TempPath, CurrentPath);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(TempPath))
                    {
                        File.Delete(TempPath);
                    }
                }
                catch (IOException)
                {
                }
            }
        }

        internal SettingsLoadResult Load()
        {
            SettingsFileError currentError = null;
            SettingsFileError previousError = null;

            if (File.Exists(CurrentPath))
            {
                try
                {
                    return new SettingsLoadResult(
                        ReadSettings(CurrentPath),
                        null,
                        null,
                        false,
                        true);
                }
                catch (Exception exception)
                {
                    currentError = new SettingsFileError(CurrentPath, exception);
                }
            }

            if (File.Exists(PreviousPath))
            {
                try
                {
                    return new SettingsLoadResult(
                        ReadSettings(PreviousPath),
                        currentError,
                        null,
                        true,
                        true);
                }
                catch (Exception exception)
                {
                    previousError = new SettingsFileError(PreviousPath, exception);
                }
            }

            return new SettingsLoadResult(
                AppSettings.CreateDefaults(),
                currentError,
                previousError,
                false,
                false);
        }

        internal static void Validate(AppSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (settings.FormatVersion != CurrentFormatVersion)
            {
                throw new ArgumentException("Unsupported settings format version.", "settings");
            }

            settings.Profiles?.Validate(settings);
            RequireDefined(settings.Profile, "Profile");
            RequireDefined(settings.FanMode, "FanMode");
            RequireDefined(settings.PowerOverlay, "PowerOverlay");
            if (settings.PowerPlan.HasValue)
            {
                RequireDefined(settings.PowerPlan.Value, "PowerPlan");
            }

            RequireDefined(settings.ChargeLimit, "ChargeLimit");

            ValidateBrightness(settings.KeyboardBrightness, "KeyboardBrightness");
            ValidateBrightness(settings.RearBrightness, "RearBrightness");

            var fanBytes = settings.FanTableBytes;
            if (fanBytes != null)
            {
                FanTableSnapshot snapshot;
                string error;
                if (!FanTableSnapshot.TryCreate(fanBytes, out snapshot, out error))
                {
                    throw new ArgumentException(error, "settings");
                }
            }

            if (settings.FanMode == AorusControl.FanMode.DynamicCustom && fanBytes == null)
            {
                throw new ArgumentException("DynamicCustom requires a fan table.", "settings");
            }

            var profiles = settings.FanProfiles ?? new List<FanProfile>();
            if (profiles.Count > FanProfiles.MaxCount)
            {
                throw new ArgumentException("No more than 6 fan profiles.", "settings");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profiles)
            {
                if (profile == null || string.IsNullOrWhiteSpace(profile.Id) || string.IsNullOrWhiteSpace(profile.Name))
                {
                    throw new ArgumentException("Fan profile is incomplete.", "settings");
                }

                FanTableSnapshot snapshot;
                string profileError;
                if (!FanTableSnapshot.TryCreate(profile.Bytes, out snapshot, out profileError))
                {
                    throw new ArgumentException(profileError, "settings");
                }

                if (!ids.Add(profile.Id) || !names.Add(profile.Name.Trim()))
                {
                    throw new ArgumentException("Fan profile ids and names must be unique.", "settings");
                }
            }

            if (!string.IsNullOrEmpty(settings.ActiveFanProfileId) && !ids.Contains(settings.ActiveFanProfileId))
            {
                throw new ArgumentException("Active fan profile is missing.", "settings");
            }
        }

        private static PersistedSettingsDocument ToDocument(AppSettings settings)
        {
            Validate(settings);
            return new PersistedSettingsDocument
            {
                FormatVersion = settings.FormatVersion,
                Profile = settings.Profile.ToString(),
                FanMode = settings.FanMode.ToString(),
                PowerOverlay = settings.PowerOverlay.ToString(),
                PowerPlan = settings.PowerPlan.HasValue ? settings.PowerPlan.Value.ToString() : null,
                DynamicBoost = settings.DynamicBoost,
                ChargeLimit = (int)settings.ChargeLimit,
                KeyboardEnabled = settings.KeyboardEnabled,
                KeyboardBrightness = settings.KeyboardBrightness,
                RearLightEnabled = settings.RearLightEnabled,
                RearBrightness = settings.RearBrightness,
                KeyboardIdleOffEnabled = settings.KeyboardIdleOffEnabled,
                StartWithWindows = settings.StartWithWindows,
                RestoreAfterSleep = settings.RestoreAfterSleep,
                PowerProfiles = settings.Profiles,
                LaunchThrottleStopOnStart = settings.LaunchThrottleStopOnStart,
                ThrottleStopPath = settings.ThrottleStopPath,
                FanTableBytes = settings.FanTableBytes,
                ActiveFanProfileId = settings.ActiveFanProfileId,
                FanProfiles = ToPersistedProfiles(settings.FanProfiles)
            };
        }

        private AppSettings ReadSettings(string path)
        {
            var document = ReadDocument(path);
            return FromDocument(document);
        }

        private PersistedSettingsDocument ReadDocument(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return (PersistedSettingsDocument)_serializer.Deserialize(stream);
            }
        }

        private static AppSettings FromDocument(PersistedSettingsDocument document)
        {
            if (document == null)
            {
                throw new FormatException("Settings document is empty.");
            }

            RequireDocumentFields(document);
            var settings = AppSettings.CreateDefaults();
            settings.FormatVersion = document.FormatVersion.Value;
            settings.Profile = ParseEnum<SystemProfile>(document.Profile, "Profile");
            settings.FanMode = ParseEnum<AorusControl.FanMode>(document.FanMode, "FanMode");
            settings.PowerOverlay = ParseEnum<PowerOverlayMode>(document.PowerOverlay, "PowerOverlay");
            settings.PowerPlan = string.IsNullOrWhiteSpace(document.PowerPlan)
                ? (PowerPlanMode?)null
                : ParseEnum<PowerPlanMode>(document.PowerPlan, "PowerPlan");
            settings.DynamicBoost = document.DynamicBoost.Value;
            settings.ChargeLimit = (AorusControl.ChargeLimit)document.ChargeLimit.Value;
            settings.KeyboardEnabled = document.KeyboardEnabled.Value;
            settings.KeyboardBrightness = document.KeyboardBrightness.Value;
            settings.RearLightEnabled = document.RearLightEnabled.Value;
            settings.RearBrightness = document.RearBrightness.Value;
            settings.KeyboardIdleOffEnabled = document.KeyboardIdleOffEnabled.Value;
            settings.StartWithWindows = document.StartWithWindows.Value;
            settings.RestoreAfterSleep = document.RestoreAfterSleep.Value;
            settings.Profiles = document.PowerProfiles;
            settings.LaunchThrottleStopOnStart = document.LaunchThrottleStopOnStart.GetValueOrDefault();
            settings.ThrottleStopPath = document.ThrottleStopPath;
            settings.FanTableBytes = document.FanTableBytes;
            settings.ActiveFanProfileId = document.ActiveFanProfileId;
            settings.FanProfiles = FromPersistedProfiles(document.FanProfiles);
            FanProfiles.MigrateLegacy(settings);
            Validate(settings);
            return settings;
        }

        private static void RequireDocumentFields(PersistedSettingsDocument document)
        {
            if (!document.FormatVersion.HasValue)
            {
                throw new FormatException("FormatVersion is missing.");
            }

            if (string.IsNullOrWhiteSpace(document.Profile))
            {
                throw new FormatException("Profile is missing.");
            }

            if (string.IsNullOrWhiteSpace(document.FanMode))
            {
                throw new FormatException("FanMode is missing.");
            }

            if (string.IsNullOrWhiteSpace(document.PowerOverlay))
            {
                throw new FormatException("PowerOverlay is missing.");
            }

            if (!document.DynamicBoost.HasValue)
            {
                throw new FormatException("DynamicBoost is missing.");
            }

            if (!document.ChargeLimit.HasValue)
            {
                throw new FormatException("ChargeLimit is missing.");
            }

            if (!document.KeyboardEnabled.HasValue)
            {
                throw new FormatException("KeyboardEnabled is missing.");
            }

            if (!document.KeyboardBrightness.HasValue)
            {
                throw new FormatException("KeyboardBrightness is missing.");
            }

            if (!document.RearLightEnabled.HasValue)
            {
                throw new FormatException("RearLightEnabled is missing.");
            }

            if (!document.RearBrightness.HasValue)
            {
                throw new FormatException("RearBrightness is missing.");
            }

            if (!document.KeyboardIdleOffEnabled.HasValue)
            {
                throw new FormatException("KeyboardIdleOffEnabled is missing.");
            }

            if (!document.StartWithWindows.HasValue)
            {
                throw new FormatException("StartWithWindows is missing.");
            }

            if (!document.RestoreAfterSleep.HasValue)
            {
                throw new FormatException("RestoreAfterSleep is missing.");
            }
        }

        private static PersistedFanProfile[] ToPersistedProfiles(IList<FanProfile> profiles)
        {
            if (profiles == null || profiles.Count == 0)
            {
                return null;
            }

            var result = new PersistedFanProfile[profiles.Count];
            for (var index = 0; index < profiles.Count; index++)
            {
                var profile = profiles[index];
                result[index] = new PersistedFanProfile
                {
                    Id = profile.Id,
                    Name = profile.Name,
                    Bytes = profile.Bytes
                };
            }

            return result;
        }

        private static List<FanProfile> FromPersistedProfiles(PersistedFanProfile[] profiles)
        {
            var result = new List<FanProfile>();
            if (profiles == null)
            {
                return result;
            }

            foreach (var profile in profiles)
            {
                if (profile == null)
                {
                    continue;
                }

                result.Add(new FanProfile(profile.Id, profile.Name, profile.Bytes));
            }

            return result;
        }

        private static void ValidateDocument(PersistedSettingsDocument document)
        {
            FromDocument(document);
        }

        private static T ParseEnum<T>(string value, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new FormatException(fieldName + " is missing.");
            }

            T result;
            try
            {
                result = (T)Enum.Parse(typeof(T), value, false);
            }
            catch (Exception exception)
            {
                throw new FormatException(fieldName + " contains an invalid enum value.", exception);
            }

            if (!Enum.IsDefined(typeof(T), result))
            {
                throw new FormatException(fieldName + " contains an invalid enum value.");
            }

            return result;
        }

        private static void RequireDefined<T>(T value, string fieldName)
        {
            if (!Enum.IsDefined(typeof(T), value))
            {
                throw new ArgumentException(fieldName + " contains an invalid enum value.", "settings");
            }
        }

        private static void ValidateBrightness(int value, string fieldName)
        {
            if (value < 0 || value > 100 || value % 10 != 0)
            {
                throw new ArgumentException(fieldName + " must be between 0 and 100 in 10% steps.", "settings");
            }
        }
    }
}
