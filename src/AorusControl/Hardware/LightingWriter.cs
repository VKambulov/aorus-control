using System;
using System.Threading.Tasks;

namespace AorusControl.Hardware
{
    internal enum LightingWriteStatus
    {
        Rejected = 0,
        Confirmed = 1,
        Unknown = 2,
        InFlight = 3
    }

    internal sealed class LightingNativeResult
    {
        private LightingNativeResult(bool succeeded, int? errorCode, bool nativeWriteAttempted)
        {
            Succeeded = succeeded;
            ErrorCode = errorCode;
            NativeWriteAttempted = nativeWriteAttempted;
        }

        internal bool Succeeded { get; private set; }

        internal int? ErrorCode { get; private set; }

        internal bool NativeWriteAttempted { get; private set; }

        internal static LightingNativeResult Success()
        {
            return new LightingNativeResult(true, null, true);
        }

        internal static LightingNativeResult Failure(int? errorCode)
        {
            return new LightingNativeResult(false, errorCode, true);
        }

        internal static LightingNativeResult FailureBeforeNative(int? errorCode)
        {
            return new LightingNativeResult(false, errorCode, false);
        }
    }

    internal sealed class LightingWriteResult
    {
        internal LightingWriteResult(LightingWriteStatus status, int attempts, int? errorCode)
        {
            Status = status;
            Attempts = attempts;
            ErrorCode = errorCode;
        }

        internal LightingWriteStatus Status { get; private set; }

        internal int Attempts { get; private set; }

        internal int? ErrorCode { get; private set; }
    }

    internal sealed class LightingWriter
    {
        private static readonly object ProcessGateLock = new object();
        private static Task<LightingNativeResult> ProcessInFlight;

        private readonly Func<LightingZone, HidCandidate> _resolveCandidate;
        private readonly Func<HidCandidate, byte[], Task<LightingNativeResult>> _writeFeature;
        private readonly TimeSpan _deadline;
        private readonly bool _processWideGate;
        private readonly Action<LightingZone, byte, int, LightingNativeResult> _lateCompletion;
        private readonly object _gate = new object();
        private Task<LightingNativeResult> _inFlight;

        internal LightingWriter(
            Func<LightingZone, HidCandidate> resolveCandidate,
            Func<HidCandidate, byte[], Task<LightingNativeResult>> writeFeature,
            TimeSpan deadline)
            : this(resolveCandidate, writeFeature, deadline, false, null)
        {
        }

        internal LightingWriter(
            Func<LightingZone, HidCandidate> resolveCandidate,
            Func<HidCandidate, byte[], Task<LightingNativeResult>> writeFeature,
            TimeSpan deadline,
            bool processWideGate,
            Action<LightingZone, byte, int, LightingNativeResult> lateCompletion)
        {
            if (resolveCandidate == null)
            {
                throw new ArgumentNullException("resolveCandidate");
            }

            if (writeFeature == null)
            {
                throw new ArgumentNullException("writeFeature");
            }

            if (deadline <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("deadline");
            }

            _resolveCandidate = resolveCandidate;
            _writeFeature = writeFeature;
            _deadline = deadline;
            _processWideGate = processWideGate;
            _lateCompletion = lateCompletion;
        }

        internal LightingWriteResult SetStaticWhite(LightingZone zone, int brightnessPercent)
        {
            return Execute(zone, LightingController.BuildStaticWhiteReport(zone, brightnessPercent));
        }

        internal LightingWriteResult SetOff(LightingZone zone)
        {
            return Execute(zone, LightingController.BuildOffReport(zone));
        }

        internal LightingWriteResult SetIdleTimeout(bool enabled)
        {
            return Execute(LightingZone.Keyboard, LightingController.BuildIdleTimeoutReport(enabled));
        }

        internal bool WaitForIdle(TimeSpan timeout)
        {
            Task<LightingNativeResult> task;
            lock (_gate)
            {
                task = _inFlight;
            }

            if (task == null)
            {
                return true;
            }

            try
            {
                return task.Wait(timeout);
            }
            catch (AggregateException)
            {
                return true;
            }
        }

        private LightingWriteResult Execute(LightingZone zone, byte[] report)
        {
            var attempts = 0;
            var nativeWriteAttempted = false;
            int? errorCode = null;
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                HidCandidate candidate;
                try
                {
                    candidate = _resolveCandidate(zone);
                }
                catch
                {
                    return new LightingWriteResult(
                        nativeWriteAttempted ? LightingWriteStatus.Unknown : LightingWriteStatus.Rejected,
                        attempts,
                        errorCode);
                }

                if (!LightingController.IsApprovedCandidate(candidate, zone))
                {
                    return new LightingWriteResult(
                        nativeWriteAttempted ? LightingWriteStatus.Unknown : LightingWriteStatus.Rejected,
                        attempts,
                        errorCode);
                }

                Task<LightingNativeResult> task;
                if (!TryStart(candidate, report, out task))
                {
                    return new LightingWriteResult(LightingWriteStatus.InFlight, attempts, errorCode);
                }

                attempts++;
                if (!Wait(task))
                {
                    AttachLateCompletion(task, zone, report);
                    return new LightingWriteResult(LightingWriteStatus.InFlight, attempts, null);
                }

                LightingNativeResult nativeResult;
                try
                {
                    nativeResult = task.GetAwaiter().GetResult();
                }
                catch
                {
                    nativeResult = LightingNativeResult.Failure(null);
                }

                End(task);
                if (nativeResult == null)
                {
                    nativeResult = LightingNativeResult.Failure(null);
                }

                nativeWriteAttempted = nativeWriteAttempted || nativeResult.NativeWriteAttempted;
                if (nativeResult.Succeeded)
                {
                    return new LightingWriteResult(LightingWriteStatus.Confirmed, attempts, null);
                }

                errorCode = nativeResult.ErrorCode;
            }

            return new LightingWriteResult(
                nativeWriteAttempted ? LightingWriteStatus.Unknown : LightingWriteStatus.Rejected,
                attempts,
                errorCode);
        }

        private bool TryStart(HidCandidate candidate, byte[] report, out Task<LightingNativeResult> task)
        {
            lock (_gate)
            {
                if (_inFlight != null && !_inFlight.IsCompleted)
                {
                    task = _inFlight;
                    return false;
                }

                if (_processWideGate)
                {
                    lock (ProcessGateLock)
                    {
                        if (ProcessInFlight != null && !ProcessInFlight.IsCompleted)
                        {
                            task = ProcessInFlight;
                            return false;
                        }

                        task = StartNative(candidate, report);
                        _inFlight = task;
                        ProcessInFlight = task;
                        return true;
                    }
                }

                task = StartNative(candidate, report);
                _inFlight = task;
                return true;
            }
        }

        private Task<LightingNativeResult> StartNative(HidCandidate candidate, byte[] report)
        {
            try
            {
                var task = _writeFeature(candidate, (byte[])report.Clone());
                return task ?? Task.FromResult(LightingNativeResult.Failure(null));
            }
            catch
            {
                return Task.FromResult(LightingNativeResult.Failure(null));
            }
        }

        private void End(Task<LightingNativeResult> task)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_inFlight, task))
                {
                    _inFlight = null;
                }
            }

            if (_processWideGate)
            {
                lock (ProcessGateLock)
                {
                    if (ReferenceEquals(ProcessInFlight, task))
                    {
                        ProcessInFlight = null;
                    }
                }
            }
        }

        private bool Wait(Task<LightingNativeResult> task)
        {
            try
            {
                return task.Wait(_deadline);
            }
            catch (AggregateException)
            {
                return true;
            }
        }

        private void AttachLateCompletion(Task<LightingNativeResult> task, LightingZone zone, byte[] report)
        {
            task.ContinueWith(completed =>
            {
                End(task);
                if (_lateCompletion != null)
                {
                    LightingNativeResult result;
                    try
                    {
                        result = completed.IsFaulted ? LightingNativeResult.Failure(null) : completed.Result;
                    }
                    catch
                    {
                        result = LightingNativeResult.Failure(null);
                    }

                    _lateCompletion(zone, report[1], report.Length, result);
                }
            }, TaskScheduler.Default);
        }
    }
}
