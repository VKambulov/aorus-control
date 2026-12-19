using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AorusControl.Hardware;
using Microsoft.Win32;

namespace AorusControl
{
    internal static class LifecyclePolicy
    {
        internal static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(3);
        internal static readonly TimeSpan ResumeDelay = TimeSpan.FromSeconds(2);
        internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
        internal static readonly TimeSpan AcDcDebounce = TimeSpan.FromSeconds(2);
        internal static readonly TimeSpan DiscoveryWindow = TimeSpan.FromSeconds(15);
        internal static readonly TimeSpan RestoreDeadline = TimeSpan.FromSeconds(30);
        internal const int MaxDiscoveryAttempts = 6;

        internal static IReadOnlyList<TimeSpan> DiscoveryOffsets(bool resume)
        {
            var first = resume ? ResumeDelay : StartupDelay;
            var offsets = new TimeSpan[MaxDiscoveryAttempts];
            for (var index = 0; index < offsets.Length; index++)
            {
                offsets[index] = first + TimeSpan.FromTicks(RetryDelay.Ticks * index);
            }

            return offsets;
        }

        internal static bool IsCurrentGeneration(int scheduledGeneration, int currentGeneration)
        {
            return scheduledGeneration == currentGeneration;
        }

        internal static TimeSpan DelayUntil(TimeSpan offset, TimeSpan elapsed)
        {
            return offset > elapsed ? offset - elapsed : TimeSpan.Zero;
        }

        internal static TimeSpan RemainingWindow(TimeSpan elapsed)
        {
            return elapsed < DiscoveryWindow ? DiscoveryWindow - elapsed : TimeSpan.Zero;
        }

        internal static bool IsPowerSourceChange(PowerLineStatus previous, PowerLineStatus current)
        {
            return previous != current;
        }
    }

    internal static class SingleInstanceDecision
    {
        internal static bool Run(bool ownsMutex, Action signalExisting, Action start)
        {
            if (!ownsMutex)
            {
                signalExisting();
                return false;
            }

            start();
            return true;
        }
    }

    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly MainForm _form;
        private readonly AppSettings _settings;
        private readonly Func<DiscoverySnapshot> _discover;
        private readonly Func<Task<bool>> _restore;
        private bool _automaticRestoreEnabled;
        private readonly bool _dryRun;
        private readonly Icon _appIcon;
        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _reapplyItem;
        private readonly System.Windows.Forms.Timer _acDcTimer;
        private int _discoveryGeneration;
        private PowerLineStatus _lastPowerLineStatus;
        private bool _disposed;
        private int _applyGeneration;
        private int _profileRevision;

        internal TrayApplicationContext(
            MainForm form,
            AppSettings settings,
            bool dryRun,
            Func<DiscoverySnapshot> discover,
            Func<Task<bool>> restore,
            bool automaticRestoreEnabled,
            string initialNotice,
            bool startHidden = false)
        {
            _form = form ?? throw new ArgumentNullException("form");
            _settings = settings ?? throw new ArgumentNullException("settings");
            _dryRun = dryRun;
            _discover = discover;
            _restore = restore;
            _automaticRestoreEnabled = automaticRestoreEnabled;
            _lastPowerLineStatus = SystemInformation.PowerStatus.PowerLineStatus;
            if (ShouldBindContextMainForm(startHidden))
            {
                MainForm = form;
            }

            var menu = new ContextMenuStrip();
            menu.Items.Add(MenuItem(OpenLabel, (sender, args) => _form.ShowFromTray()));
            _reapplyItem = MenuItem(ReapplyLabel,
                async (sender, args) => await Reapply().ConfigureAwait(true));
            _reapplyItem.Enabled = CanReapplySaved(automaticRestoreEnabled, restore != null, dryRun);
            if (!_reapplyItem.Enabled)
            {
                _reapplyItem.ToolTipText = UiLanguage.Pick("Сначала сохраните настройки в меню «Питание и ThrottleStop».", "Save your settings in Power and ThrottleStop first.");
                _reapplyItem.AccessibleDescription = _reapplyItem.ToolTipText;
            }
            menu.Items.Add(_reapplyItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem(ExitLabel, (sender, args) => ExitApplication()));

            _appIcon = AppIcon.Load(16);
            _notifyIcon = new NotifyIcon
            {
                Text = dryRun ? "AORUS Control — DRY RUN" : "AORUS Control",
                Icon = _appIcon ?? SystemIcons.Application,
                ContextMenuStrip = menu,
                Visible = true
            };
            _notifyIcon.MouseClick += (sender, args) =>
            {
                if (ShouldOpenFromTrayClick(args.Button))
                {
                    _form.ShowFromTray();
                }
            };

            _acDcTimer = new System.Windows.Forms.Timer { Interval = (int)LifecyclePolicy.AcDcDebounce.TotalMilliseconds };
            _acDcTimer.Tick += AcDcTimerTick;
            _form.RetryRequested += RetryRequested;
            _form.ProfilesSaved += ProfilesSaved;
            _form.FormClosed += FormClosed;

            if (initialNotice != null)
            {
                _form.SetOverallStatus(initialNotice, true);
            }

            if (ShouldShowMainWindow(startHidden))
            {
                _form.Show();
            }
            else
            {
                var unused = _form.Handle;
            }

            if (!dryRun)
            {
                SystemEvents.PowerModeChanged += PowerModeChanged;
                BeginDiscovery(false, ShouldRestoreAfterDiscovery(_automaticRestoreEnabled, _dryRun), false);
            }
        }

        private void ProfilesSaved(bool applyNow)
        {
            if (_dryRun || _disposed || _restore == null) return;
            _profileRevision++;
            _applyGeneration++;
            _acDcTimer.Stop();
            _automaticRestoreEnabled = true;
            _reapplyItem.Enabled = true;
            _reapplyItem.ToolTipText = _reapplyItem.AccessibleDescription = string.Empty;
            if (applyNow) BeginDiscovery(false, true, true);
        }

        internal static bool ShouldApplySnapshot(bool requested, bool enabled, int started, int current)
        {
            return requested && enabled && started == current;
        }

        private void RetryRequested(object sender, EventArgs e)
        {
            if (_dryRun)
            {
                _form.SetOverallStatus(UiLanguage.Pick("DRY RUN: проверка оборудования не запускается", "DRY RUN: hardware check disabled"), false);
                return;
            }

            BeginDiscovery(false, ShouldRestoreAfterDiscovery(_automaticRestoreEnabled, _dryRun), true);
        }

        private void PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }
            if (_form.InvokeRequired)
            {
                try
                {
                    _form.BeginInvoke(new Action<object, PowerModeChangedEventArgs>(PowerModeChanged), sender, e);
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            if (e.Mode == PowerModes.Suspend)
            {
                _form.InvalidateRestore();
                _acDcTimer.Stop();
                Interlocked.Increment(ref _discoveryGeneration);
                return;
            }
            if (e.Mode == PowerModes.Resume)
            {
                _form.InvalidateRestore();
                _acDcTimer.Stop();
                _lastPowerLineStatus = SystemInformation.PowerStatus.PowerLineStatus;
                BeginDiscovery(true, _settings.ResumeEnabled && ShouldRestoreAfterDiscovery(_automaticRestoreEnabled, _dryRun), false);
            }
            else if (e.Mode == PowerModes.StatusChange)
            {
                var current = SystemInformation.PowerStatus.PowerLineStatus;
                if (!LifecyclePolicy.IsPowerSourceChange(_lastPowerLineStatus, current))
                {
                    return;
                }
                _form.InvalidateRestore();
                Interlocked.Increment(ref _discoveryGeneration);
                _lastPowerLineStatus = current;
                _acDcTimer.Stop();
                _acDcTimer.Start();
            }
        }

        private void AcDcTimerTick(object sender, EventArgs e)
        {
            _acDcTimer.Stop();
            BeginDiscovery(false, ShouldRestoreAfterDiscovery(_automaticRestoreEnabled, _dryRun), true);
        }

        private async void BeginDiscovery(bool resume, bool restoreAfter, bool immediate)
        {
            if (_discover == null || _disposed)
            {
                return;
            }

            var revision = _profileRevision;
            var generation = Interlocked.Increment(ref _discoveryGeneration);
            var offsets = LifecyclePolicy.DiscoveryOffsets(resume);
            var clock = Stopwatch.StartNew();
            for (var attempt = 0; attempt < offsets.Count; attempt++)
            {
                var offset = immediate ? TimeSpan.FromTicks(LifecyclePolicy.RetryDelay.Ticks * attempt) : offsets[attempt];
                var delay = LifecyclePolicy.DelayUntil(offset, clock.Elapsed);
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay).ConfigureAwait(true);
                }

                if (_disposed || !LifecyclePolicy.IsCurrentGeneration(generation, _discoveryGeneration))
                {
                    return;
                }

                DiscoverySnapshot snapshot;
                try
                {
                    var remaining = LifecyclePolicy.RemainingWindow(clock.Elapsed);
                    if (remaining == TimeSpan.Zero)
                    {
                        _form.SetOverallStatus(UiLanguage.Pick("Проверка остановлена: истекло окно 15 секунд.", "Hardware check timed out after 15 seconds."), true);
                        return;
                    }

                    var probe = Task.Run(_discover);
                    var completed = await Task.WhenAny(probe, Task.Delay(remaining)).ConfigureAwait(true);
                    if (completed != probe)
                    {
                        _form.SetOverallStatus(UiLanguage.Pick("Проверка остановлена: истекло окно 15 секунд.", "Hardware check timed out after 15 seconds."), true);
                        return;
                    }
                    snapshot = await probe.ConfigureAwait(true);
                }
                catch (Exception exception)
                {
                    _form.SetOverallStatus(UiLanguage.Pick("Проверка не выполнена: ", "Check failed: ") + exception.GetBaseException().Message, true);
                    continue;
                }

                if (_disposed || !LifecyclePolicy.IsCurrentGeneration(generation, _discoveryGeneration))
                {
                    return;
                }

                var capabilities = UiCapabilities.ForNormal(_settings, snapshot);
                _form.ApplyCapabilities(capabilities);
                var policy = DeviceDiscovery.EvaluatePolicy(snapshot);
                bool allReady = policy.FansWriteAvailable && policy.ChargeWriteAvailable &&
                    policy.DynamicBoostWriteAvailable && policy.KeyboardWriteAvailable && policy.RearWriteAvailable;
                bool ready = allReady || (attempt == offsets.Count - 1 && policy.AnyVendorWriteAvailable);
                if (!ready)
                {
                    _form.SetOverallStatus(DescribeUnavailable(snapshot), true);
                    continue;
                }

                if (_automaticRestoreEnabled && revision == _profileRevision) _form.SetOverallStatus(UiLanguage.Pick("Проверка завершена.", "Check complete."), false);
                if (ShouldApplySnapshot(restoreAfter, _automaticRestoreEnabled, revision, _profileRevision) && _restore != null)
                {
                    await Reapply().ConfigureAwait(true);
                }
                return;
            }
        }

        private async Task Reapply()
        {
            if (!_automaticRestoreEnabled || _restore == null)
            {
                _form.SetOverallStatus(UiLanguage.Pick("Нет проверенных настроек для применения.", "No verified settings to apply."), true);
                return;
            }

            var generation = ++_applyGeneration;
            _reapplyItem.Enabled = false;
            try
            {
                var succeeded = await _restore().ConfigureAwait(true);
                if (_disposed || generation != _applyGeneration) return;
                _form.RefreshAfterRestore();
                var note = _form.RestoreNote ?? (succeeded ? UiLanguage.Pick("Сохранённые настройки применены.", "Saved settings applied.") : UiLanguage.Pick("Настройки применены не полностью.", "Some settings were not applied."));
                _form.SetOverallStatus(note, !succeeded);
                var caption = "AORUS · " + note;
                _notifyIcon.Text = caption.Substring(0, Math.Min(63, caption.Length));
            }
            catch (Exception exception)
            {
                if (!_disposed && generation == _applyGeneration)
                    _form.SetOverallStatus(UiLanguage.Pick("Восстановление не выполнено: ", "Restore failed: ") + exception.GetBaseException().Message, true);
            }
            finally
            {
                if (!_disposed && generation == _applyGeneration) _reapplyItem.Enabled = true;
            }
        }

        private static string DescribeUnavailable(DiscoverySnapshot snapshot)
        {
            if (snapshot == null)
            {
                return UiLanguage.Pick("Оборудование не обнаружено.", "Hardware not detected.");
            }
            if ((snapshot.Processes & ProcessProbeState.GccRunning) != 0)
            {
                return UiLanguage.Pick("Запущен GCC. Закройте его и повторите проверку.", "Close GCC, then check again.");
            }
            if ((snapshot.Processes & ProcessProbeState.OpenRgbRunning) != 0)
            {
                return UiLanguage.Pick("Запущен OpenRGB. Закройте его и повторите проверку.", "Close OpenRGB, then check again.");
            }
            if ((snapshot.Processes & ProcessProbeState.Unknown) != 0)
            {
                return UiLanguage.Pick("Не удалось проверить конфликтующие процессы.", "Could not check for conflicting processes.");
            }
            if (!string.Equals(snapshot.Model, DeviceDiscovery.SupportedModel, StringComparison.Ordinal))
            {
                return UiLanguage.Pick("Модель ноутбука не поддерживается.", "Unsupported laptop model.");
            }
            return UiLanguage.Pick("Не все интерфейсы обнаружены. Повторите проверку.", "Some interfaces are missing. Check again.");
        }

        internal static string OpenLabel => UiLanguage.Pick("Открыть", "Open");
        internal static string DiscoverLabel => UiLanguage.Pick("Проверить оборудование", "Check hardware");
        internal static string AutostartLabel => UiLanguage.Pick("Запускать с Windows", "Start with Windows");
        internal static string ReapplyLabel => UiLanguage.Pick("Повторно применить сохранённое", "Reapply saved settings");
        internal static string ExitLabel => UiLanguage.Pick("Выход", "Exit");
        internal static readonly string[] TrayMenuLabels =
        {
            OpenLabel,
            ReapplyLabel,
            ExitLabel
        };

        internal static bool CanReapplySaved(bool automaticRestoreEnabled, bool hasRestore, bool dryRun)
        {
            return automaticRestoreEnabled && hasRestore && !dryRun;
        }

        internal static bool ShouldRestoreAfterDiscovery(bool automaticRestoreEnabled, bool dryRun)
        {
            return automaticRestoreEnabled && !dryRun;
        }

        internal static bool ShouldOpenFromTrayClick(MouseButtons button)
        {
            return button == MouseButtons.Left;
        }

        internal static bool ShouldShowMainWindow(bool startHidden)
        {
            return !startHidden;
        }

        internal static bool ShouldBindContextMainForm(bool startHidden)
        {
            return !startHidden;
        }

        internal static ToolStripMenuItem CreateMenuItem(string text, EventHandler handler)
        {
            return new ToolStripMenuItem(text, null, handler);
        }

        private static ToolStripMenuItem MenuItem(string text, EventHandler handler)
        {
            return CreateMenuItem(text, handler);
        }

        private void ExitApplication()
        {
            _form.ExitFromTray();
            ExitThread();
        }

        private void FormClosed(object sender, FormClosedEventArgs e)
        {
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            DisposeOwnedResources();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeOwnedResources();
            }
            base.Dispose(disposing);
        }

        private void DisposeOwnedResources()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Interlocked.Increment(ref _discoveryGeneration);
            SystemEvents.PowerModeChanged -= PowerModeChanged;
            _acDcTimer.Stop();
            _acDcTimer.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_appIcon != null)
            {
                _appIcon.Dispose();
            }
            _form.RetryRequested -= RetryRequested;
            _form.ProfilesSaved -= ProfilesSaved;
            _form.InvalidateRestore();
        }
    }
}
