using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AorusControl.Hardware
{
    internal sealed class PowerOverlay
    {
        private const uint Success = 0;
        private readonly TimeSpan _deadline;
        private readonly SemaphoreSlim _hardwareGate;
        private readonly Func<Guid, Task<uint>> _setOverride;
        private readonly Func<Task<Tuple<uint, Guid>>> _getOverride;

        internal PowerOverlay()
            : this(TimeSpan.FromSeconds(5), null, null)
        {
        }

        internal PowerOverlay(
            TimeSpan deadline,
            Func<Guid, Task<uint>> setOverride,
            Func<Task<Tuple<uint, Guid>>> getOverride)
        {
            if (deadline <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("deadline");
            }

            _deadline = deadline;
            _hardwareGate = new SemaphoreSlim(1, 1);
            _setOverride = setOverride;
            _getOverride = getOverride;
        }

        internal static Guid GuidFor(PowerOverlayMode mode)
        {
            switch (mode)
            {
                case PowerOverlayMode.Balanced:
                    return new Guid("00000000-0000-0000-0000-000000000000");
                case PowerOverlayMode.Performance:
                    return new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
                case PowerOverlayMode.Saver:
                    return new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");
                default:
                    throw new ArgumentOutOfRangeException("mode");
            }
        }

        internal static bool IsReadBackMatch(PowerOverlayMode mode, Guid actual)
        {
            if (mode == PowerOverlayMode.Balanced && actual == new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"))
            {
                return true;
            }

            return GuidFor(mode) == actual;
        }

        internal bool Apply(PowerOverlayMode mode)
        {
            return ApplyAsync(mode).GetAwaiter().GetResult();
        }

        internal bool Confirm(PowerOverlayMode mode)
        {
            return ConfirmAsync(mode).GetAwaiter().GetResult();
        }

        internal async Task WaitForIdleAsync()
        {
            await _hardwareGate.WaitAsync().ConfigureAwait(false);
            _hardwareGate.Release();
        }

        private async Task<bool> ApplyAsync(PowerOverlayMode mode)
        {
            var guid = GuidFor(mode);
            await _hardwareGate.WaitAsync().ConfigureAwait(false);
            Task<uint> underlying;
            try
            {
                underlying = _setOverride == null
                    ? Task.Run(() => SetNative(guid))
                    : _setOverride(guid);
                if (underlying == null)
                {
                    throw new InvalidOperationException("Power overlay setter returned no task.");
                }
            }
            catch
            {
                _hardwareGate.Release();
                throw;
            }

            var completed = await Task.WhenAny(underlying, Task.Delay(_deadline)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, underlying))
            {
                HoldGateUntilCompletion(underlying);
                throw new TimeoutException("Power overlay call exceeded its 5-second deadline.");
            }

            try
            {
                return await underlying.ConfigureAwait(false) == Success;
            }
            finally
            {
                _hardwareGate.Release();
            }
        }

        private async Task<bool> ConfirmAsync(PowerOverlayMode mode)
        {
            await _hardwareGate.WaitAsync().ConfigureAwait(false);
            Task<Tuple<uint, Guid>> underlying;
            try
            {
                underlying = _getOverride == null
                    ? Task.Run(GetNative)
                    : _getOverride();
                if (underlying == null)
                {
                    throw new InvalidOperationException("Power overlay getter returned no task.");
                }
            }
            catch
            {
                _hardwareGate.Release();
                throw;
            }

            var completed = await Task.WhenAny(underlying, Task.Delay(_deadline)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, underlying))
            {
                HoldGateUntilCompletion(underlying);
                throw new TimeoutException("Power overlay read-back exceeded its 5-second deadline.");
            }

            try
            {
                var result = await underlying.ConfigureAwait(false);
                return result != null && result.Item1 == Success && IsReadBackMatch(mode, result.Item2);
            }
            finally
            {
                _hardwareGate.Release();
            }
        }

        private void HoldGateUntilCompletion<T>(Task<T> underlying)
        {
            _ = underlying.ContinueWith(
                completedTask =>
                {
                    try
                    {
                        completedTask.GetAwaiter().GetResult();
                    }
                    catch
                    {
                    }

                    _hardwareGate.Release();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private static uint SetNative(Guid guid)
        {
            return PowerSetActiveOverlayScheme(ref guid);
        }

        private static Tuple<uint, Guid> GetNative()
        {
            Guid guid;
            var result = PowerGetActualOverlayScheme(out guid);
            return Tuple.Create(result, guid);
        }

        [DllImport("powrprof.dll", EntryPoint = "PowerSetActiveOverlayScheme")]
        private static extern uint PowerSetActiveOverlayScheme(ref Guid guid);

        [DllImport("powrprof.dll", EntryPoint = "PowerGetActualOverlayScheme")]
        private static extern uint PowerGetActualOverlayScheme(out Guid guid);
    }
}
