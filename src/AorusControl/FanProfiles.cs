using System;
using System.Collections.Generic;

namespace AorusControl
{
    internal sealed class FanProfile
    {
        internal FanProfile(string id, string name, byte[] bytes)
        {
            Id = id;
            Name = name;
            _bytes = bytes == null ? null : (byte[])bytes.Clone();
        }

        internal string Id { get; private set; }

        internal string Name { get; private set; }

        internal byte[] Bytes
        {
            get { return _bytes == null ? null : (byte[])_bytes.Clone(); }
        }

        private readonly byte[] _bytes;

        internal FanProfile WithName(string name)
        {
            return new FanProfile(Id, name, Bytes);
        }

        internal FanProfile WithBytes(byte[] bytes)
        {
            return new FanProfile(Id, Name, bytes);
        }
    }

    internal static class FanProfiles
    {
        internal const int MaxCount = 6;
        internal const string ImportedId = "imported";

        internal static readonly byte[] DefaultRampBytes = BuildDefaultRamp();

        internal static void MigrateLegacy(AppSettings settings)
        {
            settings = settings ?? AppSettings.CreateDefaults();
            EnsureList(settings);
            if (settings.FanProfiles.Count > 0)
            {
                return;
            }

            if (settings.FanTableBytes == null)
            {
                return;
            }

            settings.FanProfiles.Add(new FanProfile(ImportedId, UiLanguage.Pick("Свой", "Custom"), settings.FanTableBytes));
            if (string.IsNullOrEmpty(settings.ActiveFanProfileId))
            {
                settings.ActiveFanProfileId = ImportedId;
            }
        }

        internal static FanProfile UpsertImported(AppSettings settings, byte[] bytes)
        {
            EnsureList(settings);
            FanTableSnapshot snapshot;
            string error;
            if (!FanTableSnapshot.TryCreate(bytes, out snapshot, out error))
            {
                throw new ArgumentException(error, "bytes");
            }

            var index = IndexOf(settings, ImportedId);
            if (index >= 0)
            {
                var current = settings.FanProfiles[index];
                settings.FanProfiles[index] = current.WithBytes(snapshot.Bytes);
            }
            else
            {
                settings.FanProfiles.Add(new FanProfile(ImportedId, UiLanguage.Pick("Свой", "Custom"), snapshot.Bytes));
            }

            if (string.IsNullOrEmpty(settings.ActiveFanProfileId) ||
                settings.FanMode != FanMode.DynamicCustom ||
                string.Equals(settings.ActiveFanProfileId, ImportedId, StringComparison.Ordinal))
            {
                settings.FanTableBytes = snapshot.Bytes;
                if (string.IsNullOrEmpty(settings.ActiveFanProfileId))
                {
                    settings.ActiveFanProfileId = ImportedId;
                }
            }

            return Find(settings, ImportedId);
        }

        internal static FanProfile CreateDraft(AppSettings settings)
        {
            EnsureList(settings);
            var source = ResolveCopySource(settings);
            return new FanProfile(Guid.NewGuid().ToString("N"), NextName(settings.FanProfiles), source);
        }

        internal static bool TryCommit(AppSettings settings, FanProfile profile, out string error)
        {
            error = null;
            EnsureList(settings);
            if (profile == null)
            {
                error = "Profile is missing.";
                return false;
            }

            if (settings.FanProfiles.Count >= MaxCount)
            {
                error = "No more than 6 fan profiles.";
                return false;
            }

            FanTableSnapshot snapshot;
            if (!FanTableSnapshot.TryCreate(profile.Bytes, out snapshot, out error))
            {
                return false;
            }

            var name = NormalizeName(profile.Name, out error);
            if (name == null)
            {
                return false;
            }

            if (NameTaken(settings, name, null))
            {
                error = "Profile name must be unique.";
                return false;
            }

            settings.FanProfiles.Add(new FanProfile(profile.Id, name, snapshot.Bytes));
            return true;
        }

        internal static bool TryRename(AppSettings settings, string id, string name, out string error)
        {
            error = null;
            EnsureList(settings);
            var index = IndexOf(settings, id);
            if (index < 0)
            {
                error = "Profile was not found.";
                return false;
            }

            var normalized = NormalizeName(name, out error);
            if (normalized == null)
            {
                return false;
            }

            if (NameTaken(settings, normalized, id))
            {
                error = "Profile name must be unique.";
                return false;
            }

            settings.FanProfiles[index] = settings.FanProfiles[index].WithName(normalized);
            return true;
        }

        internal static bool TryReplaceBytes(AppSettings settings, string id, byte[] bytes, out string error)
        {
            error = null;
            EnsureList(settings);
            var index = IndexOf(settings, id);
            if (index < 0)
            {
                error = "Profile was not found.";
                return false;
            }

            FanTableSnapshot snapshot;
            if (!FanTableSnapshot.TryCreate(bytes, out snapshot, out error))
            {
                return false;
            }

            settings.FanProfiles[index] = settings.FanProfiles[index].WithBytes(snapshot.Bytes);
            if (string.Equals(settings.ActiveFanProfileId, id, StringComparison.Ordinal))
            {
                settings.FanTableBytes = snapshot.Bytes;
            }

            return true;
        }

        internal static bool TryDelete(AppSettings settings, string id, out string nextActiveId, out string error)
        {
            nextActiveId = settings == null ? null : settings.ActiveFanProfileId;
            error = null;
            EnsureList(settings);
            var index = IndexOf(settings, id);
            if (index < 0)
            {
                error = "Profile was not found.";
                return false;
            }

            if (settings.FanProfiles.Count <= 1)
            {
                error = "The last fan profile cannot be deleted.";
                return false;
            }

            settings.FanProfiles.RemoveAt(index);
            if (!string.Equals(settings.ActiveFanProfileId, id, StringComparison.Ordinal))
            {
                return true;
            }

            var imported = Find(settings, ImportedId);
            nextActiveId = imported != null ? imported.Id : settings.FanProfiles[0].Id;
            settings.ActiveFanProfileId = nextActiveId;
            var selected = Find(settings, nextActiveId);
            if (selected != null)
            {
                settings.FanTableBytes = selected.Bytes;
            }

            return true;
        }

        internal static FanProfile Find(AppSettings settings, string id)
        {
            var index = IndexOf(settings, id);
            return index < 0 ? null : settings.FanProfiles[index];
        }

        internal static bool TryMovePoint(byte[] bytes, int index, byte temperature, byte pwm, out byte[] next, out string error)
        {
            next = null;
            error = null;
            FanTableSnapshot snapshot;
            if (!FanTableSnapshot.TryCreate(bytes, out snapshot, out error))
            {
                return false;
            }

            if (index < 0 || index >= FanTableSnapshot.PointCount)
            {
                error = "Point index is out of range.";
                return false;
            }

            if (temperature > 100)
            {
                temperature = 100;
            }

            if (pwm > FanTableSnapshot.MaxPwm)
            {
                pwm = FanTableSnapshot.MaxPwm;
            }

            var points = new FanPoint[FanTableSnapshot.PointCount];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = snapshot.Points[i];
            }

            var start = index;
            var end = index;
            while (start > 0 &&
                   points[start - 1].Temperature == points[index].Temperature &&
                   points[start - 1].Pwm == points[index].Pwm)
            {
                start--;
            }

            while (end + 1 < points.Length &&
                   points[end + 1].Temperature == points[index].Temperature &&
                   points[end + 1].Pwm == points[index].Pwm)
            {
                end++;
            }

            if (start > 0)
            {
                if (temperature < points[start - 1].Temperature)
                {
                    temperature = points[start - 1].Temperature;
                }

                if (pwm < points[start - 1].Pwm)
                {
                    pwm = points[start - 1].Pwm;
                }
            }

            if (end + 1 < points.Length)
            {
                if (temperature > points[end + 1].Temperature)
                {
                    temperature = points[end + 1].Temperature;
                }

                if (pwm > points[end + 1].Pwm)
                {
                    pwm = points[end + 1].Pwm;
                }
            }

            var moved = new FanPoint(temperature, pwm);
            for (var i = start; i <= end; i++)
            {
                points[i] = moved;
            }
            var built = new byte[FanTableSnapshot.ByteLength];
            for (var i = 0; i < points.Length; i++)
            {
                built[i * 2] = points[i].Temperature;
                built[i * 2 + 1] = points[i].Pwm;
            }

            FanTableSnapshot created;
            if (!FanTableSnapshot.TryCreate(built, out created, out error))
            {
                return false;
            }

            next = created.Bytes;
            return true;
        }

        internal static bool TryPlacePoint(byte[] bytes, byte temperature, byte pwm, out byte[] next, out string error)
        {
            next = null;
            error = null;
            FanTableSnapshot snapshot;
            if (!FanTableSnapshot.TryCreate(bytes, out snapshot, out error))
            {
                return false;
            }

            if (temperature > 100)
            {
                temperature = 100;
            }

            if (pwm > FanTableSnapshot.MaxPwm)
            {
                pwm = FanTableSnapshot.MaxPwm;
            }

            var donor = -1;
            var runStart = 0;
            for (var index = 1; index <= FanTableSnapshot.PointCount; index++)
            {
                if (index < FanTableSnapshot.PointCount &&
                    snapshot.Points[index].Temperature == snapshot.Points[runStart].Temperature &&
                    snapshot.Points[index].Pwm == snapshot.Points[runStart].Pwm)
                {
                    continue;
                }

                if (index - runStart > 1)
                {
                    donor = index - 1;
                }

                runStart = index;
            }

            if (donor < 0)
            {
                error = "No stacked point is available.";
                return false;
            }

            var remaining = new List<FanPoint>(FanTableSnapshot.PointCount - 1);
            for (var index = 0; index < FanTableSnapshot.PointCount; index++)
            {
                if (index != donor)
                {
                    remaining.Add(snapshot.Points[index]);
                }
            }

            var insert = 0;
            while (insert < remaining.Count &&
                   (remaining[insert].Temperature < temperature ||
                    (remaining[insert].Temperature == temperature && remaining[insert].Pwm <= pwm)))
            {
                insert++;
            }

            if (insert > 0)
            {
                if (temperature < remaining[insert - 1].Temperature)
                {
                    temperature = remaining[insert - 1].Temperature;
                }

                if (pwm < remaining[insert - 1].Pwm)
                {
                    pwm = remaining[insert - 1].Pwm;
                }
            }

            if (insert < remaining.Count)
            {
                if (temperature > remaining[insert].Temperature)
                {
                    temperature = remaining[insert].Temperature;
                }

                if (pwm > remaining[insert].Pwm)
                {
                    pwm = remaining[insert].Pwm;
                }
            }

            remaining.Insert(insert, new FanPoint(temperature, pwm));
            var built = new byte[FanTableSnapshot.ByteLength];
            for (var index = 0; index < remaining.Count; index++)
            {
                built[index * 2] = remaining[index].Temperature;
                built[index * 2 + 1] = remaining[index].Pwm;
            }

            FanTableSnapshot created;
            if (!FanTableSnapshot.TryCreate(built, out created, out error))
            {
                return false;
            }

            if (BytesEqual(created.Bytes, snapshot.Bytes))
            {
                error = "Point was not placed.";
                return false;
            }

            next = created.Bytes;
            return true;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (var index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }

            return true;
        }

        internal static string NextName(IList<FanProfile> profiles)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (profiles != null)
            {
                foreach (var profile in profiles)
                {
                    if (profile != null && profile.Name != null)
                    {
                        used.Add(profile.Name.Trim());
                    }
                }
            }

            for (var number = 2; number < 100; number++)
            {
                var name = UiLanguage.Pick("Профиль ", "Profile ") + number;
                if (!used.Contains(name))
                {
                    return name;
                }
            }

            return UiLanguage.Pick("Профиль ", "Profile ") + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static byte[] ResolveCopySource(AppSettings settings)
        {
            var active = Find(settings, settings.ActiveFanProfileId);
            if (active != null)
            {
                return active.Bytes;
            }

            var imported = Find(settings, ImportedId);
            if (imported != null)
            {
                return imported.Bytes;
            }

            if (settings.FanProfiles.Count > 0)
            {
                return settings.FanProfiles[0].Bytes;
            }

            if (settings.FanTableBytes != null)
            {
                return settings.FanTableBytes;
            }

            return DefaultRampBytes;
        }

        private static void EnsureList(AppSettings settings)
        {
            if (settings.FanProfiles == null)
            {
                settings.FanProfiles = new List<FanProfile>();
            }
        }

        private static int IndexOf(AppSettings settings, string id)
        {
            if (settings == null || settings.FanProfiles == null || string.IsNullOrEmpty(id))
            {
                return -1;
            }

            for (var index = 0; index < settings.FanProfiles.Count; index++)
            {
                if (string.Equals(settings.FanProfiles[index].Id, id, StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return -1;
        }

        private static string NormalizeName(string name, out string error)
        {
            error = null;
            if (name == null || name.Trim().Length == 0)
            {
                error = "Profile name is required.";
                return null;
            }

            return name.Trim();
        }

        private static bool NameTaken(AppSettings settings, string name, string exceptId)
        {
            foreach (var profile in settings.FanProfiles)
            {
                if (exceptId != null && string.Equals(profile.Id, exceptId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static byte[] BuildDefaultRamp()
        {
            return new byte[]
            {
                40, 50, 45, 70, 50, 90, 55, 110, 60, 130,
                65, 150, 70, 170, 75, 190, 80, 210, 85, 229,
                90, 229, 95, 229, 100, 229, 100, 229, 100, 229
            };
        }
    }
}
