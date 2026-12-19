using System;
using System.Windows.Forms;

namespace AorusControl
{
    // Optional XML extension. An absent element means a legacy single set of preferences.
    public sealed class PowerProfiles
    {
        public bool Separate { get; set; }
        public int CommonThrottleStop { get; set; }
        public SourcePreset Ac { get; set; }
        public SourcePreset Battery { get; set; }

        internal static PowerProfiles FromCurrent(AppSettings settings)
        {
            return new PowerProfiles
            {
                Ac = SourcePreset.Capture(settings),
                Battery = SourcePreset.Capture(settings)
            };
        }

        internal void Validate(AppSettings settings)
        {
            CheckSlot(CommonThrottleStop);
            if (!Separate && Ac == null && Battery == null) return;
            if (Ac == null || Battery == null) throw new FormatException(UiLanguage.Pick("Один из профилей питания не задан.", "One power profile is missing."));
            Ac.Validate(settings);
            Battery.Validate(settings);
        }

        internal static void CheckSlot(int slot)
        {
            if (slot < 0 || slot > 4) throw new FormatException(UiLanguage.Pick("Неизвестный профиль ThrottleStop.", "Unknown ThrottleStop profile."));
        }

        internal SourcePreset ForSource(PowerLineStatus source)
        {
            if (!Separate) return null;
            if (source == PowerLineStatus.Online) return Ac;
            if (source == PowerLineStatus.Offline) return Battery;
            return null;
        }

        internal int Slot(PowerLineStatus source)
        {
            return Separate ? (ForSource(source)?.ThrottleStop ?? 0) : CommonThrottleStop;
        }

        internal bool References(string id)
        {
            return !string.IsNullOrEmpty(id) && (Ac?.CurveId == id || Battery?.CurveId == id);
        }
    }

    public sealed class SourcePreset
    {
        public string Fan { get; set; }
        public string CurveId { get; set; }
        public string Plan { get; set; }
        public bool? Boost { get; set; }
        public int? Keyboard { get; set; }
        public int? Rear { get; set; }
        public int ThrottleStop { get; set; }

        internal static SourcePreset Capture(AppSettings s)
        {
            return new SourcePreset
            {
                Fan = s.FanMode.ToString(),
                CurveId = s.FanMode == FanMode.DynamicCustom ? s.ActiveFanProfileId : null,
                Plan = s.PowerPlan?.ToString(),
                Boost = s.DynamicBoost,
                Keyboard = s.KeyboardEnabled ? s.KeyboardBrightness : 0,
                Rear = s.RearLightEnabled ? s.RearBrightness : 0
            };
        }

        internal void Validate(AppSettings settings)
        {
            PowerProfiles.CheckSlot(ThrottleStop);
            if (Fan == null || !Enum.IsDefined(typeof(FanMode), Fan) ||
                (Plan != null && !Enum.IsDefined(typeof(PowerPlanMode), Plan)) || !Boost.HasValue ||
                !ValidLevel(Keyboard) || !ValidLevel(Rear))
                throw new FormatException(UiLanguage.Pick("Проверьте параметры профиля питания.", "Check the power profile settings."));
            if (Fan == FanMode.DynamicCustom.ToString())
            {
                if (string.IsNullOrEmpty(CurveId) || FanProfiles.Find(settings, CurveId) == null)
                    throw new FormatException(UiLanguage.Pick("Не найдена кривая из профиля питания.", "Power profile fan curve not found."));
            }
            else if (!string.IsNullOrEmpty(CurveId)) throw new FormatException(UiLanguage.Pick("Лишняя кривая в профиле питания.", "Unexpected fan curve in power profile."));
        }

        private static bool ValidLevel(int? value)
        {
            return value >= 0 && value <= 100 && value % 10 == 0;
        }

        internal void ApplyTo(AppSettings settings)
        {
            Validate(settings);
            settings.FanMode = (FanMode)Enum.Parse(typeof(FanMode), Fan);
            if (settings.FanMode == FanMode.DynamicCustom)
            {
                var profile = FanProfiles.Find(settings, CurveId);
                settings.ActiveFanProfileId = profile.Id;
                settings.FanTableBytes = profile.Bytes;
            }
            settings.PowerPlan = Plan == null ? (PowerPlanMode?)null : (PowerPlanMode)Enum.Parse(typeof(PowerPlanMode), Plan);
            settings.DynamicBoost = Boost.Value;
            settings.KeyboardEnabled = Keyboard.Value > 0;
            if (settings.KeyboardEnabled) settings.KeyboardBrightness = Keyboard.Value;
            settings.RearLightEnabled = Rear.Value > 0;
            if (settings.RearLightEnabled) settings.RearBrightness = Rear.Value;
        }
    }
}
