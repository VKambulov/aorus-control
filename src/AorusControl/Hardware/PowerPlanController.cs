using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AorusControl.Hardware
{
    internal sealed class PowerPlanInfo
    {
        internal PowerPlanInfo(Guid id, string friendlyName)
        {
            Id = id;
            FriendlyName = friendlyName ?? string.Empty;
        }

        internal Guid Id { get; private set; }

        internal string FriendlyName { get; private set; }
    }

    internal sealed class PowerPlanController
    {
        internal static readonly Guid BalancedId = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        internal static readonly Guid HighPerformanceId = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        internal static readonly Guid UltimatePerformanceId = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");
        internal static readonly Guid PowerSaverId = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");

        private const uint Success = 0;
        private const uint ErrorNoMoreItems = 259;
        private const uint AccessScheme = 16;

        private readonly Func<IList<PowerPlanInfo>> _listOverride;
        private readonly Func<Guid, Guid> _duplicateOverride;
        private readonly Func<Guid, uint> _setOverride;
        private readonly Func<Guid> _getOverride;

        internal PowerPlanController()
            : this(null, null, null, null)
        {
        }

        internal PowerPlanController(
            Func<IList<PowerPlanInfo>> listOverride,
            Func<Guid, Guid> duplicateOverride,
            Func<Guid, uint> setOverride,
            Func<Guid> getOverride)
        {
            _listOverride = listOverride;
            _duplicateOverride = duplicateOverride;
            _setOverride = setOverride;
            _getOverride = getOverride;
        }

        internal static Guid TemplateGuid(PowerPlanMode mode)
        {
            switch (mode)
            {
                case PowerPlanMode.PowerSaver:
                    return PowerSaverId;
                case PowerPlanMode.Balanced:
                    return BalancedId;
                case PowerPlanMode.HighPerformance:
                    return HighPerformanceId;
                case PowerPlanMode.UltimatePerformance:
                    return UltimatePerformanceId;
                default:
                    throw new ArgumentOutOfRangeException("mode");
            }
        }

        internal static string DisplayName(PowerPlanMode mode)
        {
            switch (mode)
            {
                case PowerPlanMode.PowerSaver:
                    return "Экономия энергии";
                case PowerPlanMode.Balanced:
                    return "Сбалансированная";
                case PowerPlanMode.HighPerformance:
                    return "Высокая производительность";
                case PowerPlanMode.UltimatePerformance:
                    return "Максимальная производительность";
                default:
                    throw new ArgumentOutOfRangeException("mode");
            }
        }

        internal static Guid ResolveOrCreate(
            PowerPlanMode mode,
            IList<PowerPlanInfo> listed,
            Func<Guid, Guid> duplicate)
        {
            var existing = FindExisting(mode, listed);
            if (existing.HasValue)
            {
                return existing.Value;
            }

            if (mode == PowerPlanMode.Balanced)
            {
                return BalancedId;
            }

            if (duplicate == null)
            {
                throw new ArgumentNullException("duplicate");
            }

            return duplicate(TemplateGuid(mode));
        }

        internal OperationResult Apply(PowerPlanMode mode)
        {
            try
            {
                var listed = _listOverride == null ? ListNative() : _listOverride();
                var target = ResolveOrCreate(
                    mode,
                    listed,
                    _duplicateOverride == null ? new Func<Guid, Guid>(DuplicateNative) : _duplicateOverride);
                var set = _setOverride == null ? SetNative(target) : _setOverride(target);
                if (set != Success)
                {
                    return new OperationResult(false, true, "PowerSetActiveScheme returned " + set + ".");
                }

                var actual = _getOverride == null ? GetNative() : _getOverride();
                if (actual != target)
                {
                    return new OperationResult(false, true, "Active power plan read-back did not match.");
                }

                return new OperationResult(true, true, null);
            }
            catch (Exception exception)
            {
                return new OperationResult(false, true, exception.GetBaseException().Message);
            }
        }

        internal static Guid? FindExisting(PowerPlanMode mode, IList<PowerPlanInfo> listed)
        {
            if (listed == null)
            {
                return null;
            }

            var template = TemplateGuid(mode);
            for (var index = 0; index < listed.Count; index++)
            {
                var item = listed[index];
                if (item == null)
                {
                    continue;
                }

                if (item.Id == template || NamesMatch(mode, item.FriendlyName))
                {
                    return item.Id;
                }
            }

            return null;
        }

        internal static bool NamesMatch(PowerPlanMode mode, string friendlyName)
        {
            if (string.IsNullOrWhiteSpace(friendlyName))
            {
                return false;
            }

            var name = friendlyName.Trim();
            switch (mode)
            {
                case PowerPlanMode.PowerSaver:
                    return EqualsName(name, "Power saver") || EqualsName(name, "Экономия энергии");
                case PowerPlanMode.Balanced:
                    return EqualsName(name, "Balanced") || EqualsName(name, "Сбалансированная");
                case PowerPlanMode.HighPerformance:
                    return EqualsName(name, "High performance") || EqualsName(name, "Высокая производительность");
                case PowerPlanMode.UltimatePerformance:
                    return EqualsName(name, "Ultimate Performance") || EqualsName(name, "Максимальная производительность");
                default:
                    return false;
            }
        }

        private static bool EqualsName(string actual, string expected)
        {
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }

        private static IList<PowerPlanInfo> ListNative()
        {
            var listed = new List<PowerPlanInfo>();
            for (uint index = 0; ; index++)
            {
                var bufferSize = 16u;
                var buffer = Marshal.AllocHGlobal((int)bufferSize);
                try
                {
                    var status = PowerEnumerate(
                        IntPtr.Zero,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        AccessScheme,
                        index,
                        buffer,
                        ref bufferSize);
                    if (status == ErrorNoMoreItems)
                    {
                        break;
                    }

                    if (status != Success)
                    {
                        throw new InvalidOperationException("PowerEnumerate returned " + status + ".");
                    }

                    var guid = (Guid)Marshal.PtrToStructure(buffer, typeof(Guid));
                    listed.Add(new PowerPlanInfo(guid, ReadFriendlyName(guid)));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }

            return listed;
        }

        private static string ReadFriendlyName(Guid scheme)
        {
            var size = 0u;
            PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
            if (size == 0)
            {
                return string.Empty;
            }

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, buffer, ref size) != Success)
                {
                    return string.Empty;
                }

                return Marshal.PtrToStringUni(buffer) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static Guid DuplicateNative(Guid source)
        {
            var sourceCopy = source;
            IntPtr destination;
            var status = PowerDuplicateScheme(IntPtr.Zero, ref sourceCopy, out destination);
            if (status != Success || destination == IntPtr.Zero)
            {
                throw new InvalidOperationException("PowerDuplicateScheme returned " + status + ".");
            }

            try
            {
                return (Guid)Marshal.PtrToStructure(destination, typeof(Guid));
            }
            finally
            {
                LocalFree(destination);
            }
        }

        private static uint SetNative(Guid scheme)
        {
            var copy = scheme;
            return PowerSetActiveScheme(IntPtr.Zero, ref copy);
        }

        private static Guid GetNative()
        {
            IntPtr pointer;
            var status = PowerGetActiveScheme(IntPtr.Zero, out pointer);
            if (status != Success || pointer == IntPtr.Zero)
            {
                throw new InvalidOperationException("PowerGetActiveScheme returned " + status + ".");
            }

            try
            {
                return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid));
            }
            finally
            {
                LocalFree(pointer);
            }
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerEnumerate(
            IntPtr rootPowerKey,
            IntPtr schemeGuid,
            IntPtr subGroupOfPowerSettingsGuid,
            uint accessFlags,
            uint index,
            IntPtr buffer,
            ref uint bufferSize);

        [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
        private static extern uint PowerReadFriendlyName(
            IntPtr rootPowerKey,
            ref Guid schemeGuid,
            IntPtr subGroupOfPowerSettingsGuid,
            IntPtr powerSettingGuid,
            IntPtr buffer,
            ref uint bufferSize);

        [DllImport("powrprof.dll")]
        private static extern uint PowerDuplicateScheme(IntPtr rootPowerKey, ref Guid sourceSchemeGuid, out IntPtr destinationSchemeGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr handle);
    }
}
