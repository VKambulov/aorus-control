using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Forms;

namespace AorusControl
{
    internal sealed class ControlCoordinator
    {
        internal sealed class Dependencies
        {
            internal Func<FanMode, FanTableSnapshot, Task<FanApplyResult>> ApplyFan { get; set; }
            internal Func<PowerOverlayMode, Task<OperationResult>> ApplyOverlay { get; set; }
            internal Func<PowerPlanMode, Task<OperationResult>> ApplyPowerPlan { get; set; }
            internal Func<bool, Task<OperationResult>> ApplyDynamicBoost { get; set; }
            internal Func<string, Task<OperationResult>> ApplyCpu { get; set; }
            internal Func<ChargeLimit, Task<OperationResult>> ApplyCharge { get; set; }
            internal Func<LightingZone, bool, int, Task<OperationResult>> ApplyLighting { get; set; }
            internal Func<Task<bool>> Discover { get; set; }
            internal Func<TimeSpan, Task> Deadline { get; set; }
            internal Action<AppSettings> SaveSettings { get; set; }
            internal Func<TelemetryReading> ReadTelemetry { get; set; }
            internal Func<PowerLineStatus> PowerSource { get; set; }
            internal Func<string, Func<bool>, Task<OperationResult>> StartThrottleStop { get; set; }
            internal Func<string, int, Func<bool>, Task<OperationResult>> SwitchThrottleStop { get; set; }
            internal Action<string, string, bool> Log { get; set; }
        }

        private readonly AppSettings _settings;
        private readonly TimeSpan _deadline;
        private readonly Dependencies _dependencies;
        private readonly object _queueGate = new object();
        private readonly List<QueueItem> _pending = new List<QueueItem>();
        private Task _worker = Task.CompletedTask;
        private bool _workerRunning;
        private bool _keyboardIdleDimmed;
        private int _restoreGeneration;
        private bool _companionStarted;
        internal string NvThermalNote { get; private set; }
        internal string QuietWarning
        {
            get
            {
                return Fan.State == ApplyState.Confirmed && Fan.HasConfirmed && Fan.Confirmed == FanMode.Quiet &&
                    !string.IsNullOrWhiteSpace(NvThermalNote)
                    ? UiLanguage.Pick("Вентиляторы: Quiet. Тихий режим NVIDIA не подтверждён.", "Fans: Quiet. NVIDIA quiet mode could not be confirmed.") : null;
            }
        }
        internal string ChargeNote { get; private set; }
        internal string RestoreNote { get; private set; }

        internal void CancelRestore()
        {
            Interlocked.Increment(ref _restoreGeneration);
        }

        internal ControlCoordinator(AppSettings settings, TimeSpan deadline, Dependencies dependencies)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (deadline <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("deadline");
            }

            if (dependencies == null || dependencies.ApplyFan == null || dependencies.ApplyOverlay == null ||
                dependencies.ApplyDynamicBoost == null || dependencies.ApplyCpu == null || dependencies.ApplyCharge == null ||
                dependencies.ApplyLighting == null || dependencies.Discover == null || dependencies.Deadline == null ||
                dependencies.SaveSettings == null)
            {
                throw new ArgumentException("All coordinator dependencies are required.", "dependencies");
            }

            _settings = settings;
            _deadline = deadline;
            _dependencies = dependencies;
            Fan = new BlockState<FanMode>();
            PowerOverlay = new BlockState<PowerOverlayMode>();
            PowerPlan = new BlockState<PowerPlanMode>();
            DynamicBoost = new BlockState<bool>();
            Profile = new BlockState<SystemProfile>();
            Charge = new BlockState<ChargeLimit>();
            Keyboard = new BlockState<LightingSetting>();
            Rear = new BlockState<LightingSetting>();
            LoadDesiredFromSettings();
            ReadTelemetry = dependencies.ReadTelemetry;
        }

        internal BlockState<FanMode> Fan { get; private set; }
        internal BlockState<PowerOverlayMode> PowerOverlay { get; private set; }
        internal BlockState<PowerPlanMode> PowerPlan { get; private set; }
        internal BlockState<bool> DynamicBoost { get; private set; }
        internal BlockState<SystemProfile> Profile { get; private set; }
        internal BlockState<ChargeLimit> Charge { get; private set; }
        internal BlockState<LightingSetting> Keyboard { get; private set; }
        internal BlockState<LightingSetting> Rear { get; private set; }
        internal bool KeyboardIdleDimmed { get { return _keyboardIdleDimmed; } }
        internal Func<TelemetryReading> ReadTelemetry { get; private set; }

        internal async Task<bool> WaitForIdle()
        {
            Task worker;
            lock (_queueGate)
            {
                worker = _worker;
            }

            await worker.ConfigureAwait(false);
            return true;
        }

        internal FanProfile CreateFanProfileDraft()
        {
            return FanProfiles.CreateDraft(_settings);
        }

        internal Task<bool> SelectFanProfile(string id)
        {
            var profile = FanProfiles.Find(_settings, id);
            if (profile == null)
            {
                return Task.FromResult(false);
            }

            _settings.ActiveFanProfileId = profile.Id;
            _settings.FanTableBytes = profile.Bytes;
            return SetFanMode(FanMode.DynamicCustom);
        }

        internal Task<bool> SaveFanProfile(FanProfile profile)
        {
            if (profile == null)
            {
                return Task.FromResult(false);
            }

            var existing = FanProfiles.Find(_settings, profile.Id);
            string error;
            if (existing == null)
            {
                if (!FanProfiles.TryCommit(_settings, profile, out error))
                {
                    return Task.FromResult(false);
                }

                return SelectFanProfile(profile.Id);
            }

            if (!FanProfiles.TryRename(_settings, profile.Id, profile.Name, out error) ||
                !FanProfiles.TryReplaceBytes(_settings, profile.Id, profile.Bytes, out error))
            {
                return Task.FromResult(false);
            }

            if (string.Equals(_settings.ActiveFanProfileId, profile.Id, StringComparison.Ordinal))
            {
                return SetFanMode(FanMode.DynamicCustom);
            }

            try
            {
                _dependencies.SaveSettings(_settings);
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        internal Task<bool> DeleteFanProfile(string id)
        {
            string nextActiveId;
            string error;
            if (_settings.Profiles?.References(id) == true)
            {
                Fan.LastError = UiLanguage.Pick("Сначала смените кривую в профилях питания.", "Select a different curve in the power profiles first.");
                return Task.FromResult(false);
            }
            var wasActive = string.Equals(_settings.ActiveFanProfileId, id, StringComparison.Ordinal);
            if (!FanProfiles.TryDelete(_settings, id, out nextActiveId, out error))
            {
                return Task.FromResult(false);
            }

            if (wasActive)
            {
                return SelectFanProfile(nextActiveId);
            }

            try
            {
                _dependencies.SaveSettings(_settings);
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        internal Task<bool> SetFanMode(FanMode mode)
        {
            SetDesired(Fan, mode);
            return Enqueue("fan", () => Begin(Fan, mode), () => ApplyFan(mode), result =>
            {
                CompleteFan(mode, (FanExecution)result, true);
                return Fan.State == ApplyState.Confirmed;
            }, () => Timeout(Fan));
        }

        internal Task<bool> SetPowerOverlay(PowerOverlayMode mode)
        {
            SetDesired(PowerOverlay, mode);
            if (mode == PowerOverlayMode.Performance && !HasSafeFanState())
            {
                Block(PowerOverlay, "Performance requires a confirmed fan state.");
                return Task.FromResult(false);
            }

            return Enqueue(
                "overlay",
                () => Begin(PowerOverlay, mode),
                () => ApplySingle(() => _dependencies.ApplyOverlay(mode)),
                result =>
                {
                    CompletePowerOverlay(mode, ((SingleExecution)result).Result, true);
                    return PowerOverlay.State == ApplyState.Confirmed;
                },
                () => Timeout(PowerOverlay));
        }

        internal Task<bool> SetPowerPlan(PowerPlanMode mode)
        {
            SetDesired(PowerPlan, mode);
            if (_dependencies.ApplyPowerPlan == null)
            {
                Block(PowerPlan, "Windows power plan apply is not wired.");
                return Task.FromResult(false);
            }

            return Enqueue(
                "power-plan",
                () => Begin(PowerPlan, mode),
                () => ApplySingle(() => _dependencies.ApplyPowerPlan(mode)),
                result =>
                {
                    CompletePowerPlan(mode, ((SingleExecution)result).Result, true);
                    return PowerPlan.State == ApplyState.Confirmed;
                },
                () => Timeout(PowerPlan));
        }

        internal async Task<bool> SetDynamicBoost(bool enabled)
        {
            SetDesired(DynamicBoost, enabled);
            if (enabled && !HasSafeFanState())
            {
                if (!await SetFanMode(_settings.FanMode).ConfigureAwait(false) || !HasSafeFanState())
                {
                    Block(
                        DynamicBoost,
                        string.IsNullOrWhiteSpace(Fan.LastError)
                            ? "Dynamic Boost On requires a confirmed fan state."
                            : Fan.LastError);
                    return false;
                }
            }

            return await Enqueue(
                "dynamicBoost",
                () => Begin(DynamicBoost, enabled),
                () => ApplyDynamicBoost(enabled),
                result =>
                {
                    CompleteDynamicBoost(enabled, (DynamicBoostExecution)result, true);
                    return DynamicBoost.State == ApplyState.Confirmed;
                },
                () => Timeout(DynamicBoost)).ConfigureAwait(false);
        }

        internal Task<bool> SetProfile(SystemProfile profile)
        {
            var definition = ProfileDefinition.ForDefault(profile);
            SetDesired(Profile, profile);
            SetDesired(PowerOverlay, definition.PowerOverlay);
            SetDesired(DynamicBoost, definition.DynamicBoostEnabled);

            if (!CanApplyProfile(definition))
            {
                Block(Profile, "The selected profile requires a confirmed fan state.");
                return Task.FromResult(false);
            }

            return Enqueue(
                "profile",
                () => Begin(Profile, profile),
                () => ApplyProfile(definition),
                result =>
                {
                    CompleteProfile(profile, definition, (ProfileExecution)result, true);
                    return Profile.State == ApplyState.Confirmed;
                },
                () =>
                {
                    Timeout(Profile);
                    Timeout(PowerOverlay);
                    Timeout(DynamicBoost);
                });
        }

        internal Task<bool> SetChargeLimit(ChargeLimit limit)
        {
            SetDesired(Charge, limit);
            return Enqueue(
                "charge",
                () => Begin(Charge, limit),
                () => ApplySingle(() => _dependencies.ApplyCharge(limit)),
                result =>
                {
                    CompleteCharge(limit, ((SingleExecution)result).Result, true);
                    return Charge.State == ApplyState.Confirmed;
                },
                () => Timeout(Charge));
        }

        internal Task<bool> SetKeyboardIdleOff(bool enabled)
        {
            var previous = _settings.KeyboardIdleOffEnabled;
            _settings.KeyboardIdleOffEnabled = enabled;
            try
            {
                _dependencies.SaveSettings(_settings);
            }
            catch
            {
                _settings.KeyboardIdleOffEnabled = previous;
                return Task.FromResult(false);
            }

            if (!enabled && _keyboardIdleDimmed)
            {
                return ApplyKeyboardIdleDim(false);
            }

            return Task.FromResult(true);
        }

        internal Task<bool> ApplyKeyboardIdleDim(bool dim)
        {
            if (!_settings.KeyboardEnabled || _settings.KeyboardBrightness <= 0)
            {
                _keyboardIdleDimmed = false;
                return Task.FromResult(true);
            }

            if (_keyboardIdleDimmed == dim)
            {
                return Task.FromResult(true);
            }

            var lit = !dim;
            return Enqueue(
                "keyboard-idle",
                () => { },
                () => ApplySingle(() => _dependencies.ApplyLighting(LightingZone.Keyboard, lit, _settings.KeyboardBrightness)),
                result =>
                {
                    var operation = ((SingleExecution)result).Result;
                    if (operation != null && operation.Succeeded)
                    {
                        _keyboardIdleDimmed = dim;
                        return true;
                    }

                    return false;
                },
                () => { },
                true);
        }

        internal Task<bool> SetLighting(LightingZone zone, bool enabled, int brightness)
        {
            if (zone == LightingZone.Keyboard)
            {
                _keyboardIdleDimmed = false;
            }

            var setting = new LightingSetting(enabled, brightness);
            var state = zone == LightingZone.Keyboard ? Keyboard : Rear;
            SetDesired(state, setting);
            return Enqueue(
                zone == LightingZone.Keyboard ? "keyboard" : "rear",
                () => Begin(state, setting),
                () => ApplySingle(() => _dependencies.ApplyLighting(zone, enabled, brightness)),
                result =>
                {
                    CompleteLighting(zone, setting, ((SingleExecution)result).Result, true);
                    return state.State == ApplyState.Confirmed;
                },
                () => Timeout(state));
        }

        internal Task<bool> Restore()
        {
            var generation = Interlocked.Increment(ref _restoreGeneration);
            var source = _dependencies.PowerSource?.Invoke() ?? PowerLineStatus.Unknown;
            bool Current() => generation == Volatile.Read(ref _restoreGeneration) &&
                (_dependencies.PowerSource == null || _dependencies.PowerSource() == source);
            RestoreNote = null;
            ChargeNote = null;
            return Enqueue("restore", () => { }, () => ApplyRestore(source, Current), result =>
            {
                if (generation != Volatile.Read(ref _restoreGeneration)) return false;
                var restore = result as RestoreExecution;
                if (!Current() || restore == null || !restore.Discovered)
                {
                    RestoreNote = !Current() ? UiLanguage.Pick("Питание изменилось. Применение остановлено.", "Power source changed. Stopped applying settings.")
                        : (restore == null ? result.Error : UiLanguage.Pick("Нет доступа к оборудованию или неизвестен источник питания.", "Hardware unavailable or power source unknown."));
                    Block(Fan, RestoreNote);
                    Block(PowerPlan, RestoreNote);
                    Block(DynamicBoost, RestoreNote);
                    Block(Charge, RestoreNote);
                    Block(Keyboard, RestoreNote);
                    Block(Rear, RestoreNote);
                    return false;
                }
                restore.Preset?.ApplyTo(_settings);
                LoadDesiredFromSettings();
                CompleteRestore(restore);
                RestoreNote = source == PowerLineStatus.Offline ? UiLanguage.Pick("Батарея", "Battery") :
                    (source == PowerLineStatus.Online ? UiLanguage.Pick("Сеть", "AC") : UiLanguage.Pick("Настройки", "Settings"));
                RestoreNote += restore.Succeeded ? UiLanguage.Pick(": применено", ": applied") : UiLanguage.Pick(": применено частично", ": partially applied");
                if (restore.Throttle != null && !restore.Throttle.Succeeded)
                    RestoreNote += " · " + restore.Throttle.Error;
                else if (restore.Slot != 0)
                    RestoreNote += restore.Throttle?.Succeeded == true ? " · ThrottleStop №" + restore.Slot
                        : " · " + (restore.Throttle?.Error ?? UiLanguage.Pick("ThrottleStop не переключён", "ThrottleStop profile not switched"));
                return restore.Succeeded;
            }, () =>
            {
                if (Interlocked.CompareExchange(ref _restoreGeneration, generation + 1, generation) != generation)
                    return;
                RestoreNote = UiLanguage.Pick("Время восстановления истекло.", "Settings restore timed out.");
                Timeout(Fan);
                Timeout(PowerPlan);
                Timeout(DynamicBoost);
                Timeout(Charge);
                Timeout(Keyboard);
                Timeout(Rear);
            });
        }

        private Task<bool> Enqueue(string key, Action start, Func<Task<Execution>> execute, Func<Execution, bool> complete, Action timeout, bool coalesce = false)
        {
            var item = new QueueItem(key, start, execute, complete, timeout);
            lock (_queueGate)
            {
                for (var index = 0; index < _pending.Count; index++)
                {
                    if (_pending[index].Key == key)
                    {
                        if (coalesce)
                        {
                            return _pending[index].Completion.Task;
                        }

                        _pending[index].Completion.TrySetResult(false);
                        _pending[index] = item;
                        return item.Completion.Task;
                    }
                }

                _pending.Add(item);
                if (!_workerRunning)
                {
                    _workerRunning = true;
                    _worker = RunWorker();
                }
            }

            return item.Completion.Task;
        }

        private async Task RunWorker()
        {
            while (true)
            {
                QueueItem item;
                lock (_queueGate)
                {
                    if (_pending.Count == 0)
                    {
                        _workerRunning = false;
                        return;
                    }

                    item = _pending[0];
                    _pending.RemoveAt(0);
                }

                Task<Execution> operation;
                try
                {
                    item.Start();
                    operation = item.Execute();
                    if (operation == null)
                    {
                        operation = Task.FromResult<Execution>(new SingleExecution(Failure(false, "Operation returned no task.")));
                    }
                }
                catch (Exception exception)
                {
                    operation = Task.FromResult<Execution>(new SingleExecution(Failure(false, Error(exception))));
                }

                Task deadline;
                try
                {
                    deadline = _dependencies.Deadline(_deadline);
                    if (deadline == null)
                    {
                        deadline = Task.CompletedTask;
                    }
                }
                catch
                {
                    deadline = Task.CompletedTask;
                }

                var completed = await Task.WhenAny(operation, deadline).ConfigureAwait(false);
                if (!ReferenceEquals(completed, operation))
                {
                    item.Timeout();
                    LogOperation(item.Key, false, "timeout");
                    item.Completion.TrySetResult(false);
                    try
                    {
                        await operation.ConfigureAwait(false);
                    }
                    catch
                    {
                    }

                    continue;
                }

                Execution execution;
                try
                {
                    execution = await operation.ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    execution = new SingleExecution(Failure(false, Error(exception)));
                }

                try
                {
                    var success = item.Complete(execution);
                    LogOperation(item.Key, success, execution.Error);
                    item.Completion.TrySetResult(success);
                }
                catch (Exception exception)
                {
                    item.Timeout();
                    LogOperation(item.Key, false, Error(exception));
                    item.Completion.TrySetResult(false);
                }
            }
        }

        private void LogOperation(string key, bool success, string error)
        {
            if (_dependencies.Log == null || (key == "keyboard-idle" && success)) return;
            try
            {
                var note = key == "restore" ? RestoreNote : "";
                var detail = note + "; fan=" + Fan.State + " " + Fan.LastError +
                    (NvThermalNote == null ? "" : "; NVIDIA: " + NvThermalNote) +
                    "; plan=" + PowerPlan.State + " " + PowerPlan.LastError +
                    "; boost=" + DynamicBoost.State + " " + DynamicBoost.LastError +
                    "; charge=" + Charge.State + " " + (Charge.LastError ?? ChargeNote) +
                    "; keyboard=" + Keyboard.State + " " + Keyboard.LastError +
                    "; rear=" + Rear.State + " " + Rear.LastError + "; " + error;
                _dependencies.Log(key, detail.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '), success);
            }
            catch { /* Diagnostics must never hold up the hardware queue. */ }
        }

        private async Task<Execution> ApplyFan(FanMode target, FanTableSnapshot table = null)
        {
            var targetResult = await ApplyFanResult(target, table).ConfigureAwait(false);
            if (targetResult.Succeeded)
            {
                return new FanExecution(targetResult, null);
            }

            return new FanExecution(targetResult, await ApplyFanResult(FanMode.Normal).ConfigureAwait(false));
        }

        private async Task<Execution> ApplyDynamicBoost(bool enabled)
        {
            var dynamicResult = await Invoke(() => _dependencies.ApplyDynamicBoost(enabled)).ConfigureAwait(false);
            return new DynamicBoostExecution(dynamicResult, null);
        }

        private async Task<Execution> ApplyProfile(ProfileDefinition definition)
        {
            var overlay = await Invoke(() => _dependencies.ApplyOverlay(definition.PowerOverlay)).ConfigureAwait(false);
            if (!overlay.Succeeded)
            {
                return new ProfileExecution(overlay, null, null);
            }

            var dynamicBoost = await Invoke(() => _dependencies.ApplyDynamicBoost(definition.DynamicBoostEnabled)).ConfigureAwait(false);
            if (!dynamicBoost.Succeeded)
            {
                return new ProfileExecution(overlay, dynamicBoost, null);
            }

            var cpu = await Invoke(() => _dependencies.ApplyCpu(definition.CpuTarget)).ConfigureAwait(false);
            return new ProfileExecution(overlay, dynamicBoost, cpu);
        }

        private async Task<Execution> ApplyRestore(PowerLineStatus source, Func<bool> current)
        {
            var unavailable = new RestoreExecution(false, null, null, null, null, null, null);
            var selected = _settings.Snapshot();
            var preset = selected.Profiles?.ForSource(source);
            if (selected.Profiles?.Separate == true && preset == null) return unavailable;
            preset?.ApplyTo(selected);
            int slot = selected.Profiles?.Slot(source) ?? 0;
            try
            {
                if (!current() || !await _dependencies.Discover().ConfigureAwait(false) || !current())
                    return unavailable;
            }
            catch { return unavailable; }

            var fan = (FanExecution)await ApplyFan(selected.FanMode, selected.FanTable).ConfigureAwait(false);
            if (!current()) return unavailable;
            OperationResult powerPlan = null;
            if (selected.PowerPlan.HasValue && _dependencies.ApplyPowerPlan != null)
            {
                var plan = selected.PowerPlan.Value;
                powerPlan = !fan.Succeeded && IsHighPerformance(plan)
                    ? Failure(false, UiLanguage.Pick("План не повышен: охлаждение не подтверждено.", "Power plan not raised: cooling unconfirmed."))
                    : await Invoke(() => _dependencies.ApplyPowerPlan(plan)).ConfigureAwait(false);
            }

            if (!current()) return unavailable;
            OperationResult dynamicBoost = null;
            if (fan.Succeeded || !selected.DynamicBoost)
                dynamicBoost = await Invoke(() => _dependencies.ApplyDynamicBoost(selected.DynamicBoost)).ConfigureAwait(false);

            if (!current()) return unavailable;
            var charge = await Invoke(() => _dependencies.ApplyCharge(selected.ChargeLimit)).ConfigureAwait(false);
            if (!current()) return unavailable;
            var keyboard = await Invoke(() => _dependencies.ApplyLighting(LightingZone.Keyboard,
                selected.KeyboardEnabled, selected.KeyboardBrightness)).ConfigureAwait(false);
            if (!current()) return unavailable;
            var rear = await Invoke(() => _dependencies.ApplyLighting(LightingZone.Rear,
                selected.RearLightEnabled, selected.RearBrightness)).ConfigureAwait(false);
            if (!current()) return unavailable;
            OperationResult throttle = null;
            bool launch = !_companionStarted && selected.LaunchThrottleStopOnStart &&
                _dependencies.StartThrottleStop != null;
            if (launch || slot != 0)
            {
                if (!fan.Succeeded) throttle = Failure(false, UiLanguage.Pick("ThrottleStop: охлаждение не подтверждено.", "ThrottleStop: cooling unconfirmed."));
                else
                {
                    if (launch)
                    {
                        throttle = await Invoke(() => _dependencies.StartThrottleStop(selected.ThrottleStopPath, current)).ConfigureAwait(false);
                        _companionStarted = throttle.Succeeded;
                    }
                    if (!current()) return unavailable;
                    if (slot != 0 && (throttle == null || throttle.Succeeded))
                        throttle = _dependencies.SwitchThrottleStop == null ? Failure(false, UiLanguage.Pick("ThrottleStop недоступен.", "ThrottleStop unavailable."))
                            : await Invoke(() => _dependencies.SwitchThrottleStop(selected.ThrottleStopPath, slot, current)).ConfigureAwait(false);
                }
            }
            return new RestoreExecution(true, fan, powerPlan, dynamicBoost, charge, keyboard, rear)
                { Preset = preset, Throttle = throttle, Slot = slot };
        }

        private Task<Execution> ApplySingle(Func<Task<OperationResult>> operation)
        {
            return ApplySingleCore(operation);
        }

        private async Task<Execution> ApplySingleCore(Func<Task<OperationResult>> operation)
        {
            return new SingleExecution(await Invoke(operation).ConfigureAwait(false));
        }

        private async Task<FanApplyResult> ApplyFanResult(FanMode mode, FanTableSnapshot table = null)
        {
            try
            {
                var result = await _dependencies.ApplyFan(mode, mode == FanMode.DynamicCustom ? table ?? _settings.FanTable : null).ConfigureAwait(false);
                return result ?? new FanApplyResult(false, false, 0, "Fan operation returned no result.");
            }
            catch (Exception exception)
            {
                return new FanApplyResult(false, false, 0, Error(exception));
            }
        }

        private static async Task<OperationResult> Invoke(Func<Task<OperationResult>> operation)
        {
            try
            {
                var result = await operation().ConfigureAwait(false);
                return result ?? Failure(false, "Operation returned no result.");
            }
            catch (Exception exception)
            {
                return Failure(false, Error(exception));
            }
        }

        private void CompleteFan(FanMode target, FanExecution execution, bool persist)
        {
            NvThermalNote = execution.Target.Succeeded && !string.IsNullOrWhiteSpace(execution.Target.Error)
                ? "SetNvThermalTarget(" + (target == FanMode.Quiet ? "1" : "0") + "): " + execution.Target.Error : null;
            if (execution.Target.Succeeded)
            {
                if (persist)
                {
                    var previous = _settings.FanMode;
                    try
                    {
                        _settings.FanMode = target;
                        _dependencies.SaveSettings(_settings);
                    }
                    catch (Exception exception)
                    {
                        _settings.FanMode = previous;
                        Fail(Fan, true, Error(exception));
                        return;
                    }
                }

                Fan.Applying = default(FanMode);
                Fan.HasApplying = false;
                Fan.Confirmed = target;
                Fan.HasConfirmed = true;
                Fan.LastError = null;
                Fan.LastWriteOccurred = true;
                Fan.State = ApplyState.Confirmed;
                return;
            }

            var anyWriteOccurred = execution.Target.AnyWriteOccurred ||
                (execution.Failsafe != null && execution.Failsafe.AnyWriteOccurred);
            var error = execution.Failsafe != null && !execution.Failsafe.Succeeded
                ? execution.Failsafe.Error
                : execution.Target.Error;
            Fail(Fan, anyWriteOccurred, error);
            if (execution.Failsafe != null && execution.Failsafe.Succeeded)
            {
                Fan.Confirmed = FanMode.Normal;
                Fan.HasConfirmed = true;
            }
        }

        private void CompletePowerOverlay(PowerOverlayMode mode, OperationResult result, bool persist)
        {
            var previous = _settings.PowerOverlay;
            CompleteBlock(PowerOverlay, mode, result, persist, () => _settings.PowerOverlay = mode, () => _settings.PowerOverlay = previous);
        }

        private void CompletePowerPlan(PowerPlanMode mode, OperationResult result, bool persist)
        {
            var previous = _settings.PowerPlan;
            CompleteBlock(PowerPlan, mode, result, persist, () => _settings.PowerPlan = mode, () => _settings.PowerPlan = previous);
        }

        private void CompleteDynamicBoost(bool enabled, DynamicBoostExecution execution, bool persist)
        {
            var previous = _settings.DynamicBoost;
            CompleteBlock(DynamicBoost, enabled, execution.DynamicBoost, persist, () => _settings.DynamicBoost = enabled, () => _settings.DynamicBoost = previous);
            if (execution.Cpu != null && !execution.Cpu.Succeeded)
            {
                Fail(Profile, execution.Cpu.AnyWriteOccurred, execution.Cpu.Error);
            }
        }

        private void CompleteProfile(SystemProfile profile, ProfileDefinition definition, ProfileExecution execution, bool persist)
        {
            var overlayConfirmed = false;
            var dynamicBoostConfirmed = false;
            if (execution.Overlay != null)
            {
                CompletePowerOverlay(definition.PowerOverlay, execution.Overlay, persist);
                overlayConfirmed = PowerOverlay.State == ApplyState.Confirmed;
            }

            if (execution.DynamicBoost != null)
            {
                CompleteDynamicBoost(definition.DynamicBoostEnabled, new DynamicBoostExecution(execution.DynamicBoost, null), persist);
                dynamicBoostConfirmed = DynamicBoost.State == ApplyState.Confirmed;
            }

            if (execution.Succeeded && overlayConfirmed && dynamicBoostConfirmed)
            {
                var previous = _settings.Profile;
                CompleteConfirmed(Profile, profile, persist, () => _settings.Profile = profile, () => _settings.Profile = previous);
                return;
            }

            var error = !overlayConfirmed ? PowerOverlay.LastError :
                (!dynamicBoostConfirmed ? DynamicBoost.LastError : execution.Error);
            Fail(Profile, execution.AnyWriteOccurred, error);
        }

        private void CompleteCharge(ChargeLimit limit, OperationResult result, bool persist)
        {
            ChargeNote = result?.Succeeded == true ? result.Error : null;
            var previous = _settings.ChargeLimit;
            CompleteBlock(Charge, limit, result, persist, () => _settings.ChargeLimit = limit, () => _settings.ChargeLimit = previous);
        }

        private void CompleteLighting(LightingZone zone, LightingSetting setting, OperationResult result, bool persist)
        {
            var state = zone == LightingZone.Keyboard ? Keyboard : Rear;
            var previousEnabled = zone == LightingZone.Keyboard ? _settings.KeyboardEnabled : _settings.RearLightEnabled;
            var previousBrightness = zone == LightingZone.Keyboard ? _settings.KeyboardBrightness : _settings.RearBrightness;
            CompleteBlock(
                state,
                setting,
                result,
                persist,
                () =>
                {
                    if (zone == LightingZone.Keyboard)
                    {
                        _settings.KeyboardEnabled = setting.Enabled;
                        _settings.KeyboardBrightness = setting.Brightness;
                    }
                    else
                    {
                        _settings.RearLightEnabled = setting.Enabled;
                        _settings.RearBrightness = setting.Brightness;
                    }
                },
                () =>
                {
                    if (zone == LightingZone.Keyboard)
                    {
                        _settings.KeyboardEnabled = previousEnabled;
                        _settings.KeyboardBrightness = previousBrightness;
                    }
                    else
                    {
                        _settings.RearLightEnabled = previousEnabled;
                        _settings.RearBrightness = previousBrightness;
                    }
                });
        }

        private void CompleteRestore(RestoreExecution execution)
        {
            if (!execution.Discovered)
            {
                Block(Fan, "Hardware discovery failed.");
                return;
            }

            if (!_settings.PowerPlan.HasValue) PowerPlan = new BlockState<PowerPlanMode>();
            CompleteFan(_settings.FanMode, execution.Fan, false);
            if (_settings.PowerPlan.HasValue && execution.PowerPlan != null)
            {
                CompletePowerPlan(_settings.PowerPlan.Value, execution.PowerPlan, false);
            }

            if (execution.DynamicBoost != null)
            {
                CompleteDynamicBoost(_settings.DynamicBoost, new DynamicBoostExecution(execution.DynamicBoost, null), false);
            }
            else if (_settings.DynamicBoost)
            {
                Block(DynamicBoost, "Dynamic Boost On was skipped after a fan failure.");
            }

            CompleteCharge(_settings.ChargeLimit, execution.Charge, false);
            CompleteLighting(LightingZone.Keyboard, new LightingSetting(_settings.KeyboardEnabled, _settings.KeyboardBrightness), execution.Keyboard, false);
            CompleteLighting(LightingZone.Rear, new LightingSetting(_settings.RearLightEnabled, _settings.RearBrightness), execution.Rear, false);
            if (execution.Keyboard != null && execution.Keyboard.Succeeded)
            {
                _keyboardIdleDimmed = false;
            }
        }

        private void CompleteBlock<T>(BlockState<T> state, T value, OperationResult result, bool persist, Action set, Action rollback)
        {
            if (result == null || !result.Succeeded)
            {
                Fail(state, result != null && result.AnyWriteOccurred, result == null ? "Operation returned no result." : result.Error);
                return;
            }

            CompleteConfirmed(state, value, persist, set, rollback);
        }

        private void CompleteConfirmed<T>(BlockState<T> state, T value, bool persist, Action set, Action rollback)
        {
            if (persist)
            {
                try
                {
                    set();
                    _dependencies.SaveSettings(_settings);
                }
                catch (Exception exception)
                {
                    rollback();
                    Fail(state, true, Error(exception));
                    return;
                }
            }

            state.Applying = default(T);
            state.HasApplying = false;
            state.Confirmed = value;
            state.HasConfirmed = true;
            state.LastError = null;
            state.LastWriteOccurred = true;
            state.State = ApplyState.Confirmed;
        }

        private void LoadDesiredFromSettings()
        {
            SetDesired(Fan, _settings.FanMode);
            SetDesired(PowerOverlay, _settings.PowerOverlay);
            if (_settings.PowerPlan.HasValue)
            {
                SetDesired(PowerPlan, _settings.PowerPlan.Value);
            }

            SetDesired(DynamicBoost, _settings.DynamicBoost);
            SetDesired(Profile, _settings.Profile);
            SetDesired(Charge, _settings.ChargeLimit);
            SetDesired(Keyboard, new LightingSetting(_settings.KeyboardEnabled, _settings.KeyboardBrightness));
            SetDesired(Rear, new LightingSetting(_settings.RearLightEnabled, _settings.RearBrightness));
        }

        private static void SetDesired<T>(BlockState<T> state, T value)
        {
            state.Desired = value;
            state.LastError = null;
        }

        private static void Begin<T>(BlockState<T> state, T value)
        {
            state.Applying = value;
            state.HasApplying = true;
            state.LastWriteOccurred = false;
            state.State = ApplyState.Applying;
        }

        private static void Timeout<T>(BlockState<T> state)
        {
            state.Applying = default(T);
            state.HasApplying = false;
            state.State = ApplyState.Unknown;
            state.LastWriteOccurred = true;
            state.LastError = "Operation timed out.";
        }

        private static void Block<T>(BlockState<T> state, string error)
        {
            state.Applying = default(T);
            state.HasApplying = false;
            state.State = ApplyState.Unknown;
            state.LastWriteOccurred = false;
            state.LastError = error;
        }

        private static void Fail<T>(BlockState<T> state, bool anyWriteOccurred, string error)
        {
            state.Applying = default(T);
            state.HasApplying = false;
            state.State = anyWriteOccurred ? ApplyState.Partial : ApplyState.Unknown;
            state.LastWriteOccurred = anyWriteOccurred;
            state.LastError = error;
        }

        internal static bool IsHighPerformance(PowerPlanMode mode)
        {
            return mode == PowerPlanMode.HighPerformance || mode == PowerPlanMode.UltimatePerformance;
        }

        private bool HasSafeFanState()
        {
            return Fan.State == ApplyState.Confirmed && Fan.HasConfirmed;
        }

        private bool CanApplyProfile(ProfileDefinition definition)
        {
            return HasSafeFanState() || definition.CpuTarget == "dc";
        }

        private sealed class QueueItem
        {
            internal QueueItem(string key, Action start, Func<Task<Execution>> execute, Func<Execution, bool> complete, Action timeout)
            {
                Key = key;
                Start = start;
                Execute = execute;
                Complete = complete;
                Timeout = timeout;
                Completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            internal string Key { get; private set; }
            internal Action Start { get; private set; }
            internal Func<Task<Execution>> Execute { get; private set; }
            internal Func<Execution, bool> Complete { get; private set; }
            internal Action Timeout { get; private set; }
            internal TaskCompletionSource<bool> Completion { get; private set; }
        }

        private abstract class Execution
        {
            internal abstract bool Succeeded { get; }
            internal abstract bool AnyWriteOccurred { get; }
            internal abstract string Error { get; }
        }

        private sealed class SingleExecution : Execution
        {
            internal SingleExecution(OperationResult result) { Result = result; }
            internal OperationResult Result { get; private set; }
            internal override bool Succeeded { get { return Result.Succeeded; } }
            internal override bool AnyWriteOccurred { get { return Result.AnyWriteOccurred; } }
            internal override string Error { get { return Result.Error; } }
        }

        private sealed class FanExecution : Execution
        {
            internal FanExecution(FanApplyResult target, FanApplyResult failsafe) { Target = target; Failsafe = failsafe; }
            internal FanApplyResult Target { get; private set; }
            internal FanApplyResult Failsafe { get; private set; }
            internal override bool Succeeded { get { return Target.Succeeded; } }
            internal override bool AnyWriteOccurred { get { return Target.AnyWriteOccurred; } }
            internal override string Error { get { return Target.Error; } }
        }

        private sealed class DynamicBoostExecution : Execution
        {
            internal DynamicBoostExecution(OperationResult dynamicBoost, OperationResult cpu) { DynamicBoost = dynamicBoost; Cpu = cpu; }
            internal OperationResult DynamicBoost { get; private set; }
            internal OperationResult Cpu { get; private set; }
            internal override bool Succeeded { get { return DynamicBoost.Succeeded && (Cpu == null || Cpu.Succeeded); } }
            internal override bool AnyWriteOccurred { get { return DynamicBoost.AnyWriteOccurred || (Cpu != null && Cpu.AnyWriteOccurred); } }
            internal override string Error { get { return !DynamicBoost.Succeeded ? DynamicBoost.Error : (Cpu == null ? null : Cpu.Error); } }
        }

        private sealed class ProfileExecution : Execution
        {
            internal ProfileExecution(OperationResult overlay, OperationResult dynamicBoost, OperationResult cpu) { Overlay = overlay; DynamicBoost = dynamicBoost; Cpu = cpu; }
            internal OperationResult Overlay { get; private set; }
            internal OperationResult DynamicBoost { get; private set; }
            internal OperationResult Cpu { get; private set; }
            internal override bool Succeeded { get { return Overlay != null && Overlay.Succeeded && DynamicBoost != null && DynamicBoost.Succeeded && Cpu != null && Cpu.Succeeded; } }
            internal override bool AnyWriteOccurred { get { return (Overlay != null && Overlay.AnyWriteOccurred) || (DynamicBoost != null && DynamicBoost.AnyWriteOccurred) || (Cpu != null && Cpu.AnyWriteOccurred); } }
            internal override string Error { get { return Overlay != null && !Overlay.Succeeded ? Overlay.Error : (DynamicBoost != null && !DynamicBoost.Succeeded ? DynamicBoost.Error : (Cpu == null ? "CPU was not applied." : Cpu.Error)); } }
        }

        private sealed class RestoreExecution : Execution
        {
            internal RestoreExecution(bool discovered, FanExecution fan, OperationResult powerPlan, OperationResult dynamicBoost, OperationResult charge, OperationResult keyboard, OperationResult rear)
            {
                Discovered = discovered; Fan = fan; PowerPlan = powerPlan; DynamicBoost = dynamicBoost; Charge = charge; Keyboard = keyboard; Rear = rear;
            }
            internal bool Discovered { get; private set; }
            internal SourcePreset Preset { get; set; }
            internal OperationResult Throttle { get; set; }
            internal int Slot { get; set; }
            internal FanExecution Fan { get; private set; }
            internal OperationResult PowerPlan { get; private set; }
            internal OperationResult DynamicBoost { get; private set; }
            internal OperationResult Charge { get; private set; }
            internal OperationResult Keyboard { get; private set; }
            internal OperationResult Rear { get; private set; }
            internal override bool Succeeded
            {
                get
                {
                    return Discovered && Fan != null && Fan.Succeeded && (PowerPlan == null || PowerPlan.Succeeded) &&
                        All(DynamicBoost, Charge, Keyboard, Rear) && (Throttle == null ? Slot == 0 : Throttle.Succeeded);
                }
            }
            internal override bool AnyWriteOccurred { get { return Fan != null && Fan.AnyWriteOccurred; } }
            internal override string Error { get { return Succeeded ? null : "Restore did not complete."; } }
            private static bool All(params OperationResult[] results) { foreach (var result in results) { if (result == null || !result.Succeeded) { return false; } } return true; }
        }

        private static OperationResult Failure(bool anyWriteOccurred, string error)
        {
            return new OperationResult(false, anyWriteOccurred, error);
        }

        private static string Error(Exception exception)
        {
            return exception == null ? "Operation failed." : exception.GetBaseException().Message;
        }
    }
}
