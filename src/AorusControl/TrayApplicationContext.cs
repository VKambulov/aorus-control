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
        private readonly bool _automaticRestoreEnabled;
        private readonly bool _dryRun;
        private readonly Icon _appIcon;
        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _reapplyItem;
        private readonly System.Windows.Forms.Timer _acDcTimer;
        private int _discoveryGeneration;
        private PowerLineStatus _lastPowerLineStatus;
        private bool _disposed;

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
                _reapplyItem.ToolTipText = "Недоступно до интегрированных аппаратных canary.";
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

        private void RetryRequested(object sender, EventArgs e)
        {
            if (_dryRun)
            {
                _form.SetOverallStatus("DRY RUN: проверка оборудования не запускается", false);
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

            if (e.Mode == PowerModes.Resume)
            {
                BeginDiscovery(true, ShouldRestoreAfterDiscovery(_automaticRestoreEnabled, _dryRun), false);
            }
            else if (e.Mode == PowerModes.StatusChange)
            {
                var current = SystemInformation.PowerStatus.PowerLineStatus;
                if (!LifecyclePolicy.IsPowerSourceChange(_lastPowerLineStatus, current))
                {
                    return;
                }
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
                        _form.SetOverallStatus("Проверка остановлена: истекло окно 15 секунд.", true);
                        return;
                    }

                    var probe = Task.Run(_discover);
                    var completed = await Task.WhenAny(probe, Task.Delay(remaining)).ConfigureAwait(true);
                    if (completed != probe)
                    {
                        _form.SetOverallStatus("Проверка остановлена: истекло окно 15 секунд.", true);
                        return;
                    }
                    snapshot = await probe.ConfigureAwait(true);
                }
                catch (Exception exception)
                {
                    _form.SetOverallStatus("Проверка не выполнена: " + exception.GetBaseException().Message, true);
                    continue;
                }

                if (_disposed || !LifecyclePolicy.IsCurrentGeneration(generation, _discoveryGeneration))
                {
                    return;
                }

                var capabilities = UiCapabilities.ForNormal(_settings, snapshot);
                _form.ApplyCapabilities(capabilities);
                var ready = string.Equals(snapshot.Model, DeviceDiscovery.SupportedModel, StringComparison.Ordinal) &&
                    snapshot.Processes == ProcessProbeState.Clear &&
                    snapshot.KeyboardEnumerationComplete && snapshot.RearEnumerationComplete;
                if (!ready)
                {
                    _form.SetOverallStatus(DescribeUnavailable(snapshot), true);
                    continue;
                }

                _form.SetOverallStatus("Проверка завершена.", false);
                if (restoreAfter && _automaticRestoreEnabled && _restore != null)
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
                _form.SetOverallStatus("Повторное применение недоступно до интегрированных canary.", true);
                return;
            }

            _reapplyItem.Enabled = false;
            try
            {
                var succeeded = await _restore().ConfigureAwait(true);
                _form.SetOverallStatus(succeeded ? "Сохранённые настройки применены." : "Настройки применены не полностью.", !succeeded);
            }
            catch (Exception exception)
            {
                _form.SetOverallStatus("Восстановление не выполнено: " + exception.GetBaseException().Message, true);
            }
            finally
            {
                _reapplyItem.Enabled = true;
            }
        }

        private static string DescribeUnavailable(DiscoverySnapshot snapshot)
        {
            if (snapshot == null)
            {
                return "Оборудование не обнаружено.";
            }
            if ((snapshot.Processes & ProcessProbeState.GccRunning) != 0)
            {
                return "Запущен GCC. Закройте его и повторите проверку.";
            }
            if ((snapshot.Processes & ProcessProbeState.OpenRgbRunning) != 0)
            {
                return "Запущен OpenRGB. Закройте его и повторите проверку.";
            }
            if ((snapshot.Processes & ProcessProbeState.Unknown) != 0)
            {
                return "Не удалось проверить конфликтующие процессы.";
            }
            if (!string.Equals(snapshot.Model, DeviceDiscovery.SupportedModel, StringComparison.Ordinal))
            {
                return "Модель ноутбука не поддерживается.";
            }
            return "Не все интерфейсы обнаружены. Повторите проверку.";
        }

        internal const string OpenLabel = "Открыть";
        internal const string DiscoverLabel = "Проверить оборудование";
        internal const string AutostartLabel = "Запускать с Windows";
        internal const string ReapplyLabel = "Повторно применить сохранённое";
        internal const string ExitLabel = "Выход";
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
        }
    }
}
