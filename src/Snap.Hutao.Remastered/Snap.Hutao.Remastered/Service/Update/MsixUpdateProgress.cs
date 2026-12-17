// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using DevWinUI;
using Microsoft.UI.Dispatching;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Logging;
using Windows.ApplicationModel;
using Windows.Management.Deployment;
using Windows.Win32.Foundation;
using Windows.Win32.System.Recovery;
using Win32PInvoke = global::Windows.Win32.PInvoke;

namespace Snap.Hutao.Remastered.Service.Update;

[Service(ServiceLifetime.Singleton)]
public sealed class MsixUpdateProgress(ITaskContext taskContext)
{
    private static readonly TimeSpan ProgressIdleTimeout = TimeSpan.FromSeconds(30);

    private GrowlHandle? card;
    private DispatcherQueueTimer? progressIdleTimer;
    private (double Percentage, bool IsQueued)? lastProgress;
    private PackageCatalog? catalog;
    private Guid? windowsUpdate;
    private bool manualUpdate;
    private bool restartPending;

    // The main dispatcher owns the Growl card and update state. The catalog
    // callback only reads the manual-update flag to suppress duplicate events.
    public bool IsUpdating => manualUpdate || (windowsUpdate.HasValue && progressIdleTimer is not null) || restartPending;

    public void StartObserving()
    {
        if (catalog is not null || !RuntimeEnvironment.IsPackaged)
        {
            return;
        }

        try
        {
            // Catalog notifications are live and approximate. They cannot recover
            // progress that Windows reported before this process subscribed.
            PackageCatalog current = PackageCatalog.OpenForCurrentPackage();
            current.PackageUpdating += OnPackageUpdating;
            catalog = current;
        }
        catch (Exception exception)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Package update monitoring unavailable ({exception.HResult:X8})", "update"));
        }
    }

    public async ValueTask StopAsync()
    {
        await taskContext.SwitchToMainThreadAsync();
        if (catalog is { } currentCatalog)
        {
            currentCatalog.PackageUpdating -= OnPackageUpdating;
            catalog = null;
        }

        CloseCard();
        GrowlGlobal.ClearAll();
        windowsUpdate = null;
    }

    public async ValueTask RunAsync(Func<IProgress<DeploymentProgress>, Task<DeploymentResult>> deploy, uint downloadProgressLimit = 0)
    {
        await taskContext.SwitchToMainThreadAsync();
        if (IsUpdating || XamlApplicationLifetime.Exiting)
        {
            return;
        }

        DispatcherQueueTimer progressTimer = taskContext.DispatcherQueue.CreateTimer();
        progressTimer.Interval = TimeSpan.FromMilliseconds(100);
        manualUpdate = true;
        try
        {
            GrowlHandle? progressCard = ShowProgress(SH.ServiceUpdateMsixDeploymentTitle);
            DeploymentProgressBuffer progress = new();
            // Sample the latest report at 10 Hz so deployment callbacks do not
            // queue a separate Growl update for every reported value.
            progressTimer.Tick += (_, _) =>
            {
                if (progressIdleTimer is null || XamlApplicationLifetime.Exiting)
                {
                    progressTimer.Stop();
                }
                else if (progress.TakeLatest() is { } value)
                {
                    UpdateCardProgress(progressCard, value.percentage, isQueued: value.state == DeploymentProgressState.Queued,
                        downloadActive: value.percentage < downloadProgressLimit);
                }
            };
            progressTimer.Start();

            // Obtaining the WinRT operation can call Windows synchronously.
            // Keep its setup off the dispatcher as well as the deployment itself.
            await Task.Run(() => DeployAsync(deploy, progress)).ConfigureAwait(true);
            // If the old packaged process is still alive, its running version
            // does not change until it exits and the new package is launched.
            restartPending = RuntimeEnvironment.IsPackaged;
            if (!XamlApplicationLifetime.Exiting)
            {
                ShowRestartNotice();
            }
        }
        catch
        {
            CloseCard();
            throw;
        }
        finally
        {
            progressTimer.Stop();
            manualUpdate = false;
        }
    }

    private static async Task DeployAsync(Func<IProgress<DeploymentProgress>, Task<DeploymentResult>> deploy, IProgress<DeploymentProgress> progress)
    {
        bool registered = false;
        if (RuntimeEnvironment.IsPackaged)
        {
            // The deployment flags let Windows close the old process. For a
            // desktop MSIX, separately register this instance for update restart.
            // Windows decides whether to relaunch and can skip a process that
            // has run for less than 60 seconds. Failure to register is nonfatal.
            // https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-registerapplicationrestart
            const REGISTER_APPLICATION_RESTART_FLAGS Flags = REGISTER_APPLICATION_RESTART_FLAGS.RESTART_NO_CRASH
                | REGISTER_APPLICATION_RESTART_FLAGS.RESTART_NO_HANG
                | REGISTER_APPLICATION_RESTART_FLAGS.RESTART_NO_REBOOT;
            HRESULT registration = Win32PInvoke.RegisterApplicationRestart(default(PCWSTR), Flags);
            registered = registration.Value >= 0;
            if (!registered)
            {
                SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Could not register update restart ({registration.Value:X8})", "update"));
            }
        }

        try
        {
            // The operation can fail through the await or return an extended
            // deployment error. Only show completion if neither occurred.
            DeploymentResult result = await deploy(progress).ConfigureAwait(false);
            if (result.ExtendedErrorCode is { HResult: < 0 } failure)
            {
                throw failure;
            }
        }
        finally
        {
            // If Windows closed this process for the update, it owns the restart.
            // Otherwise do not retain the registration for unrelated shutdowns.
            if (registered)
            {
                _ = Win32PInvoke.UnregisterApplicationRestart();
            }
        }
    }

    private void OnPackageUpdating(PackageCatalog sender, PackageUpdatingEventArgs args)
    {
        if (Volatile.Read(ref manualUpdate))
        {
            return;
        }

        // Track updates to this package family only. Automatic updates use the
        // catalog for display and do not go through manual restart registration.
        PackageId running = Package.Current.Id;
        if (args.TargetPackage?.Id is not { } target || target.FamilyName != running.FamilyName || target.FullName == running.FullName)
        {
            return;
        }

        Guid activity = args.ActivityId;
        double progress = Math.Clamp(args.Progress, 0, 1) * 100;
        bool complete = args.IsComplete;
        bool failed = args.ErrorCode is { HResult: < 0 };
        taskContext.DispatcherQueue.TryEnqueue(() => ReportWindowsUpdate(sender, activity, progress, complete, failed));
    }

    private void ReportWindowsUpdate(PackageCatalog sender, Guid activity, double progress, bool complete, bool failed)
    {
        if (!ReferenceEquals(sender, catalog) || manualUpdate || restartPending || XamlApplicationLifetime.Exiting)
        {
            return;
        }

        if (complete)
        {
            if (windowsUpdate is { } tracked && tracked != activity)
            {
                return;
            }

            windowsUpdate = null;
            if (failed)
            {
                ShowNotice(SH.ServiceUpdateMsixWindowsDeploymentFailed, GrowlCardSeverity.Warning);
                return;
            }

            restartPending = true;
            ShowRestartNotice();
            return;
        }

        if (windowsUpdate != activity)
        {
            windowsUpdate = activity;
            ShowProgress(SH.ServiceUpdateMsixWindowsDeploymentTitle);
        }

        UpdateCardProgress(card, progress, isQueued: false);
    }

    private void UpdateCardProgress(GrowlHandle? progressCard, double progress, bool isQueued, bool downloadActive = false)
    {
        if (progressIdleTimer is not { } idleTimer || progressCard is null || !ReferenceEquals(progressCard, card))
        {
            return;
        }

        // Windows reports deployment progress independently of the outcome.
        // At 100%, switch to indeterminate while awaiting the operation result
        // or the catalog's completion event. Keep the last reported whole
        // percent below 100 when rounding a catalog estimate.
        double percentage = Math.Floor(progress);
        bool awaitingResult = percentage >= 100;
        (double, bool) sample = (percentage, isQueued && !awaitingResult);
        // Only a fresh download sample proves bytes arrived. Repeated Windows
        // deployment reports must not extend the wait for a result.
        if (downloadActive || lastProgress != sample)
        {
            idleTimer.Stop();
            idleTimer.Start();
        }

        if (lastProgress == sample)
        {
            return;
        }

        lastProgress = sample;
        progressCard.Update(
            subTitle: awaitingResult ? SH.ServiceUpdateMsixAwaitingDeploymentResult : string.Empty,
            progress: percentage,
            isProgressIndeterminate: isQueued || awaitingResult);
    }

    private GrowlHandle? ShowProgress(string title)
    {
        ShowNotice(title, GrowlCardSeverity.Info, showProgress: true);
        DispatcherQueueTimer idleTimer = taskContext.DispatcherQueue.CreateTimer();
        progressIdleTimer = idleTimer;
        idleTimer.Interval = ProgressIdleTimeout;
        idleTimer.IsRepeating = false;
        idleTimer.Tick += OnProgressIdle;
        idleTimer.Start();
        return card;
    }

    private void OnProgressIdle(DispatcherQueueTimer sender, object args)
    {
        if (!ReferenceEquals(sender, progressIdleTimer))
        {
            return;
        }

        // Retire only the notification. A manual deployment still owns the
        // update until it returns, and a catalog completion may arrive later.
        // The same catalog activity does not reopen an expired progress card.
        bool awaitingResult = lastProgress is { Percentage: >= 100 };
        CloseCard();
        if (awaitingResult && RuntimeEnvironment.IsPackaged && !XamlApplicationLifetime.Exiting)
        {
            ShowNotice(SH.ServiceUpdateMsixCheckAfterRestart, GrowlCardSeverity.Info, autoClose: GrowlCardAutoClose.Info);
        }
    }

    private void ShowRestartNotice()
    {
        ShowNotice(RuntimeEnvironment.IsPackaged ? SH.ServiceUpdateMsixRestart : SH.ServiceUpdateMsixOpenPackaged, GrowlCardSeverity.Success);
    }

    private void ShowNotice(string title, GrowlCardSeverity severity, bool showProgress = false, GrowlCardAutoClose autoClose = GrowlCardAutoClose.Default)
    {
        CloseCard();
        card = Growl.Show(new GrowlOptions
        {
            Title = title,
            Severity = severity,
            Scope = GrowlScope.Global,
            Position = GrowlPosition.BottomRight,
            Monitor = GrowlMonitor.Cursor,
            ShowAnimation = GrowlShowAnimation.Push,
            CloseAnimation = GrowlCloseAnimation.Slide,
            AutoClose = showProgress ? GrowlCardAutoClose.None : autoClose,
            ShowCloseButton = !showProgress,
            ShowProgress = showProgress,
            IsProgressIndeterminate = showProgress,
        });
    }

    private void CloseCard()
    {
        if (progressIdleTimer is { } idleTimer)
        {
            progressIdleTimer = null;
            idleTimer.Stop();
            idleTimer.Tick -= OnProgressIdle;
        }

        lastProgress = null;
        card?.Close();
        card = null;
    }

    private sealed class DeploymentProgressBuffer : IProgress<DeploymentProgress>
    {
        private readonly object gate = new();
        private DeploymentProgress? pending;

        public void Report(DeploymentProgress value)
        {
            lock (gate)
            {
                pending = value;
            }
        }

        public DeploymentProgress? TakeLatest()
        {
            lock (gate)
            {
                DeploymentProgress? latest = pending;
                pending = null;
                return latest;
            }
        }
    }
}
