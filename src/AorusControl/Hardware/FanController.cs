using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AorusControl.Hardware
{
    internal sealed class FanController
    {
        private readonly Func<string, IDictionary<string, object>, Task> _write;
        private readonly Action<TimeSpan> _delay;

        internal FanController(
            Func<string, IDictionary<string, object>, Task> write,
            Action<TimeSpan> delay)
        {
            if (write == null)
            {
                throw new ArgumentNullException("write");
            }

            if (delay == null)
            {
                throw new ArgumentNullException("delay");
            }

            _write = write;
            _delay = delay;
        }

        internal FanApplyResult Apply(FanMode mode, FanTableSnapshot dynamicSnapshot)
        {
            return ApplyAsync(mode, dynamicSnapshot).GetAwaiter().GetResult();
        }

        internal async Task<FanApplyResult> ApplyAsync(FanMode mode, FanTableSnapshot dynamicSnapshot, bool nvThermalAvailable = true)
        {
            var progress = new FanApplyProgress { NvThermalAvailable = nvThermalAvailable };
            try
            {
                switch (mode)
                {
                    case FanMode.Gaming:
                        await ApplyBooleanAsync("SetFixedFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetStepFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetAutoFanStatus", 1, progress).ConfigureAwait(false);
                        await ApplyNvThermalAsync(0, progress).ConfigureAwait(false);
                        break;
                    case FanMode.Quiet:
                        await ApplyBooleanAsync("SetFixedFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetStepFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetAutoFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyNvThermalAsync(1, progress).ConfigureAwait(false);
                        break;
                    case FanMode.Normal:
                        await ApplyBooleanAsync("SetFixedFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetStepFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetAutoFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyNvThermalAsync(0, progress).ConfigureAwait(false);
                        break;
                    case FanMode.Turbo:
                        await ApplyBooleanAsync("SetAutoFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyNvThermalAsync(0, progress).ConfigureAwait(false);
                        await ApplyByteAsync("SetFixedFanSpeed", 229, progress).ConfigureAwait(false);
                        await ApplyByteAsync("SetGPUFanDuty", 229, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetStepFanStatus", 1, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetFixedFanStatus", 1, progress).ConfigureAwait(false);
                        break;
                    case FanMode.DynamicCustom:
                        if (dynamicSnapshot == null)
                        {
                            return new FanApplyResult(false, false, 0, "Dynamic fan mode requires a confirmed table.");
                        }

                        await ApplyBooleanAsync("SetFixedFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetStepFanStatus", 1, progress).ConfigureAwait(false);
                        await ApplyBooleanAsync("SetAutoFanStatus", 0, progress).ConfigureAwait(false);
                        await ApplyNvThermalAsync(0, progress).ConfigureAwait(false);
                        var points = dynamicSnapshot.Points;
                        for (var index = 0; index < FanTableSnapshot.PointCount; index++)
                        {
                            var point = points[index];
                            var arguments = new Dictionary<string, object>(StringComparer.Ordinal)
                            {
                                { "Index", (byte)index },
                                { "Temperture", point.Temperature },
                                { "Value", point.Pwm }
                            };
                            await ApplyAsync("SetFanIndexValue", arguments, progress).ConfigureAwait(false);
                            _delay(TimeSpan.FromMilliseconds(50));
                        }
                        break;
                    default:
                        return new FanApplyResult(false, false, 0, "Unsupported fan mode.");
                }

                return new FanApplyResult(true, progress.AnyWriteOccurred, progress.WritesCompleted, progress.NvThermalError);
            }
            catch (Exception exception)
            {
                return new FanApplyResult(false, progress.AnyWriteOccurred, progress.WritesCompleted, exception.GetBaseException().Message);
            }
        }

        internal static FanImportResult ConfirmImport(
            Func<FanTableSnapshot> readCandidate,
            Action<FanTableSnapshot> displayCandidate,
            Action<FanTableSnapshot> saveApplicationTable)
        {
            if (readCandidate == null)
            {
                return new FanImportResult(false, null, "Fan-table reader is unavailable.");
            }

            if (displayCandidate == null)
            {
                return new FanImportResult(false, null, "Fan-table preview callback is unavailable.");
            }

            if (saveApplicationTable == null)
            {
                return new FanImportResult(false, null, "App-owned fan-table save callback is unavailable.");
            }

            FanTableSnapshot first;
            try
            {
                first = readCandidate();
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            if (first == null)
            {
                return new FanImportResult(false, null, "Fan-table candidate is unavailable.");
            }

            try
            {
                displayCandidate(first);
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            FanTableSnapshot second;
            try
            {
                second = readCandidate();
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            if (second == null || !BytesEqual(first.Bytes, second.Bytes))
            {
                return new FanImportResult(false, null, "Fan-table candidate changed before confirmation.");
            }

            try
            {
                saveApplicationTable(second);
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            return new FanImportResult(true, second, null);
        }

        internal static FanImportResult ConfirmStoredSnapshot(
            Func<FanTableSnapshot> readSnapshot,
            Action<FanTableSnapshot> displaySnapshot)
        {
            if (readSnapshot == null)
            {
                return new FanImportResult(false, null, "Persisted fan-table reader is unavailable.");
            }

            if (displaySnapshot == null)
            {
                return new FanImportResult(false, null, "Persisted fan-table preview callback is unavailable.");
            }

            FanTableSnapshot first;
            try
            {
                first = readSnapshot();
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            if (first == null)
            {
                return new FanImportResult(false, null, "Persisted fan-table snapshot is unavailable.");
            }

            try
            {
                displaySnapshot(first);
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            FanTableSnapshot second;
            try
            {
                second = readSnapshot();
            }
            catch (Exception exception)
            {
                return new FanImportResult(false, null, exception.GetBaseException().Message);
            }

            if (second == null || !BytesEqual(first.Bytes, second.Bytes))
            {
                return new FanImportResult(false, null, "Persisted fan-table snapshot changed before confirmation.");
            }

            return new FanImportResult(true, second, null);
        }

        private async Task ApplyNvThermalAsync(ushort data, FanApplyProgress progress)
        {
            try
            {
                if (!progress.NvThermalAvailable)
                {
                    progress.NvThermalError = UiLanguage.Pick("Метод WMI недоступен.", "WMI method unavailable.");
                    return;
                }
                await ApplyBooleanAsync("SetNvThermalTarget", data, progress).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                progress.NvThermalError = exception.GetBaseException().Message;
            }
        }

        private async Task ApplyBooleanAsync(
            string method,
            ushort data,
            FanApplyProgress progress)
        {
            await ApplyAsync(
                method,
                new Dictionary<string, object>(StringComparer.Ordinal) { { "Data", data } },
                progress).ConfigureAwait(false);
        }

        private async Task ApplyByteAsync(
            string method,
            byte data,
            FanApplyProgress progress)
        {
            await ApplyAsync(
                method,
                new Dictionary<string, object>(StringComparer.Ordinal) { { "Data", data } },
                progress).ConfigureAwait(false);
        }

        private async Task ApplyAsync(
            string method,
            IDictionary<string, object> arguments,
            FanApplyProgress progress)
        {
            progress.AnyWriteOccurred = true;
            var task = _write(method, arguments);
            if (task == null)
            {
                throw new InvalidOperationException("Fan WMI writer returned no task.");
            }

            await task.ConfigureAwait(false);
            progress.WritesCompleted++;
        }

        private sealed class FanApplyProgress
        {
            internal bool AnyWriteOccurred;
            internal int WritesCompleted;
            internal bool NvThermalAvailable;
            internal string NvThermalError;
        }

        private static bool BytesEqual(byte[] first, byte[] second)
        {
            if (first == null || second == null || first.Length != second.Length)
            {
                return false;
            }

            for (var index = 0; index < first.Length; index++)
            {
                if (first[index] != second[index])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
