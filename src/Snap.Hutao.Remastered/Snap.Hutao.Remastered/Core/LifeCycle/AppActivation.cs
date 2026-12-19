// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Factory.Process;
using Snap.Hutao.Remastered.Service.Hutao;
using Snap.Hutao.Remastered.Service.Job;
using Snap.Hutao.Remastered.Service.Metadata;
using Snap.Hutao.Remastered.Service.Navigation;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.Service.Update;
using Snap.Hutao.Remastered.UI.Input.HotKey;
using Snap.Hutao.Remastered.UI.Shell;
using Snap.Hutao.Remastered.UI.Windowing;
using Snap.Hutao.Remastered.UI.Xaml.View.Page;
using Snap.Hutao.Remastered.UI.Xaml.View.Window;
using Snap.Hutao.Remastered.ViewModel.Achievement;
using Snap.Hutao.Remastered.ViewModel.Game;
using Snap.Hutao.Remastered.ViewModel.Guide;
using Snap.Hutao.Remastered.Win32;
#if RELEASE && !IS_ALPHA_BUILD && !IS_CANARY_BUILD
using Snap.Hutao.Remastered.Web.MirrorChyan;
using System.Net.Http;
#endif
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Snap.Hutao.Remastered.Core.LifeCycle;

[Service(ServiceLifetime.Singleton, typeof(IAppActivation))]
[SuppressMessage("", "CA1001")]
public sealed partial class AppActivation : IAppActivation, IAppActivationActionHandlersAccess
{
    public const string Action = nameof(Action);
    public const string Uid = nameof(Uid);
    public const string LaunchGame = nameof(LaunchGame);

    private const string CategoryAchievement = "ACHIEVEMENT";
    private const string CategoryLaunch = "LAUNCH";
    private const string UrlActionImport = "/IMPORT";

    private readonly ICurrentXamlWindowReference currentXamlWindowReference;
    private readonly IServiceProvider serviceProvider;
    private readonly ITaskContext taskContext;

    private readonly AsyncLock activateLock = new();
    private int isActivating;

    [GeneratedConstructor]
    public partial AppActivation(IServiceProvider serviceProvider);

    public void RedirectedActivate(HutaoActivationArguments args)
    {
        HandleActivationExclusivelyAsync(args).SafeForget();

        async ValueTask HandleActivationExclusivelyAsync(HutaoActivationArguments args)
        {
            // Serialize *all* redirects with initial activation/initialization. Dropping
            // a redirect while initialization is active loses the launch URI.
            using (await activateLock.LockAsync().ConfigureAwait(false))
            {
                await UnsynchronizedHandleActivationAsync(args).ConfigureAwait(false);
            }

            await taskContext.SwitchToMainThreadAsync();
            if (currentXamlWindowReference.Window is { } window)
            {
                window.SwitchTo();
                window.AppWindow?.MoveInZOrderAtTop();
                window.Activate();
            }
        }
    }

    public void NotificationInvoked(AppNotificationManager manager, AppNotificationActivatedEventArgs args)
    {
        HandleAppNotificationActivationAsync(args.Arguments.AsReadOnly(), false).SafeForget();
    }

    public void ActivateAndInitialize(HutaoActivationArguments args)
    {
        if (Volatile.Read(ref isActivating) is 1)
        {
            return;
        }

        PrivateActivateAndInitializeAsync().SafeForget();

        async ValueTask PrivateActivateAndInitializeAsync()
        {
            try
            {
                using (await activateLock.LockAsync().ConfigureAwait(false))
                {
                    if (Interlocked.CompareExchange(ref isActivating, 1, 0) is not 0)
                    {
                        return;
                    }

                    await UnsynchronizedHandleActivationAsync(args).ConfigureAwait(false);
                    await UnsynchronizedHandleInitializationAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (XamlApplicationLifetime.Exiting) { }
            catch (ObjectDisposedException) when (XamlApplicationLifetime.Exiting) { }
            catch (Exception ex)
            {
                // Activation failure is fatal — the process would run without a window.
                // Show error and terminate instead of silently swallowing it.
                HutaoNative.Instance.ShowErrorMessage("Activation Error", ex.ToString());
                SentrySdk.CaptureException(ex);
                await SentrySdk.FlushAsync();
                ProcessFactory.KillCurrent();
            }
            finally
            {
                XamlApplicationLifetime.ActivationAndInitializationCompleted = true;
                Interlocked.Exchange(ref isActivating, 0);
            }
        }
    }

    public async ValueTask HandleLaunchGameActionAsync(string? uid = null)
    {
        await taskContext.SwitchToMainThreadAsync();

        switch (currentXamlWindowReference.Window)
        {
            case null:
            case MainWindow:
                if (await WaitWindowAsync<MainWindow>().ConfigureAwait(true) is not null)
                {
                    await WaitForContentLoadedAsync().ConfigureAwait(true);
                    INavigationService navigationService = serviceProvider.GetRequiredService<INavigationService>();
                    await navigationService.NavigateAsync<LaunchGamePage>(LaunchGameExtraData.CreateForUid(uid), true).ConfigureAwait(false);
                }

                return;

            default:
                Debugger.Break(); // Should never happen
                ProcessFactory.KillCurrent();
                return;
        }
    }

    public async ValueTask NavigateMainWindowAsync(Type pageType)
    {
        await taskContext.SwitchToMainThreadAsync();
        if (XamlApplicationLifetime.Exiting || currentXamlWindowReference.Window is not (MainWindow { AppWindow: not null } or null))
        {
            return;
        }

        if (await WaitWindowAsync<MainWindow>().ConfigureAwait(true) is not MainWindow mainWindow)
        {
            return;
        }

        mainWindow.Activate();
        await WaitForContentLoadedAsync().ConfigureAwait(true);
        if (!XamlApplicationLifetime.Exiting && ReferenceEquals(currentXamlWindowReference.Window, mainWindow))
        {
            INavigationService navigationService = serviceProvider.GetRequiredService<INavigationService>();
            navigationService.Navigate(pageType, NavigationExtraData.Default, syncNavigationViewItem: true);
        }
    }

    public async ValueTask HandleLaunchGameActionAutoLaunchAsync(string? uid, bool isRedirectTo)
    {
        await taskContext.SwitchToMainThreadAsync();

        switch (currentXamlWindowReference.Window)
        {
            case null:
            case MainWindow:
                if (await WaitWindowAsync<MainWindow>().ConfigureAwait(true) is not null)
                {
                    // When the window is newly created (tray-only mode), its visual tree
                    // including the NavigationView behavior may not have loaded yet.
                    // We must wait for it to load so the behavior registers for
                    // NavigationNavigateMessage before we attempt to navigate.
                    await WaitForContentLoadedAsync().ConfigureAwait(true);

                    if (isRedirectTo)
                    {
                        await LaunchGameAsync(uid).ConfigureAwait(false);
                    }
                    else
                    {
                        // 初次启动唤醒，必须使用分离的任务（不被当前步骤 await）
                        // 因为我们在等待 UnsynchronizedHandleInitializationAsync() 执行完成
                        // 但它在这个方法完全返回后才会被执行，所以不要 await 这个方法，否则会死锁，并且使用 Task 以使用 SafeForget
                        WaitInitializationAndLaunchAsync(uid).SafeForget();
                    }
                }

                return;

            default:
                Debugger.Break(); // Should never happen
                ProcessFactory.KillCurrent();
                return;
        }
    }

    [SuppressMessage("Quality", "SH003:Use ValueTask instead of Task whenever possible", Justification = "<Pending>")]
    private async Task WaitInitializationAndLaunchAsync(string? uid)
    {
        // 轮询检查初始化，直到完成为止，避免死锁
        while (!XamlApplicationLifetime.ActivationAndInitializationCompleted)
        {
            await Task.Delay(100).ConfigureAwait(false);
        }

        await taskContext.SwitchToMainThreadAsync();
        await LaunchGameAsync(uid).ConfigureAwait(false);
    }

    public async ValueTask LaunchGameAsync(string? uid)
    {
        INavigationService navigationService = serviceProvider.GetRequiredService<INavigationService>();
        await navigationService.NavigateAsync<LaunchGamePage>(LaunchGameAutoLaunchData.CreateForLaunch(uid), true).ConfigureAwait(false);
    }

    private async ValueTask UnsynchronizedHandleActivationAsync(HutaoActivationArguments args)
    {
        await taskContext.SwitchToBackgroundAsync();
        switch (args.Kind)
        {
            case HutaoActivationKind.Protocol:
                {
                    ArgumentNullException.ThrowIfNull(args.ProtocolActivatedUri);
                    await HandleProtocolActivationAsync(args.ProtocolActivatedUri, args.IsRedirectTo).ConfigureAwait(false);
                    break;
                }

            case HutaoActivationKind.Launch:
                {
                    ArgumentNullException.ThrowIfNull(args.LaunchActivatedArguments);
                    await HandleLaunchActivationAsync(args.IsRedirectTo).ConfigureAwait(false);
                    break;
                }

            case HutaoActivationKind.AppNotification:
                {
                    ArgumentNullException.ThrowIfNull(args.AppNotificationActivatedArguments);
                    await HandleAppNotificationActivationAsync(args.AppNotificationActivatedArguments, args.IsRedirectTo).ConfigureAwait(false);
                    break;
                }
        }
    }

    private async ValueTask UnsynchronizedHandleInitializationAsync()
    {
        XamlApplicationLifetime.ShutdownToken.ThrowIfCancellationRequested();
#if RELEASE && !IS_ALPHA_BUILD && !IS_CANARY_BUILD
        ReportMirrorChyanLaunchAsync().SafeForget();
#endif

        // Start the private pipe before the guide check: it is the cross-integrity activation
        // channel used by Bootstrap, and it must exist as soon as the instance does.
        serviceProvider.GetRequiredService<PrivateNamedPipeServer>().Start();

        // Sentry IpAddress Traits, should always be configured
        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            // Transient, we need the scope to manage its lifetime
            await scope.ServiceProvider.GetRequiredService<SentryIpAddressEnricher>().ConfigureAsync().ConfigureAwait(false);
        }

        // In guide
        if (UnsafeLocalSetting.Get(SettingKeys.GuideState, GuideState.Language) < GuideState.Completed)
        {
            return;
        }

        // Notify icon
        App app = serviceProvider.GetRequiredService<App>();
        await taskContext.SwitchToMainThreadAsync();
        serviceProvider.GetRequiredService<MsixUpdateProgress>().StartObserving();
        try
        {
            app.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x8001010E))
        {
            // The given object has already been closed / disposed and may no longer be used.
            ProcessFactory.KillCurrent();
        }

        lock (NotifyIconController.InitializationSyncRoot)
        {
            try
            {
                serviceProvider.GetRequiredService<NotifyIconController>().Create();
                XamlApplicationLifetime.NotifyIconCreated = true;
                WindowExtension.UpdateEfficiencyMode();
            }
            catch (Exception ex)
            {
                serviceProvider.GetRequiredService<IMessenger>().Send(InfoBarMessage.Error(new HutaoException(SH.CoreLifeCycleAppActivationNotifyIconCreateFailed, ex)));
            }
        }

        await taskContext.SwitchToBackgroundAsync();

        // Phase 1: Critical-path initialization — must complete before window is considered ready
        await Task.WhenAll(
        [
            serviceProvider.GetRequiredService<HotKeyOptions>().InitializeAsync(XamlApplicationLifetime.ShutdownToken).AsTask(),
            serviceProvider.GetRequiredService<IQuartzService>().StartAsync(XamlApplicationLifetime.ShutdownToken),
        ]).ConfigureAwait(false);

        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo("Core initialization completed", "Application"));

        // Phase 2: Non-critical background initialization — runs without blocking window readiness
        InitializeBackgroundServicesAsync().SafeForget();

        async ValueTask InitializeBackgroundServicesAsync()
        {
            await Task.WhenAll(
            [
                serviceProvider.GetRequiredService<HutaoUserOptions>().InitializeAsync().AsTask(),
                serviceProvider.GetRequiredService<IMetadataService>().InitializeInternalAsync().AsTask(),
            ]).ConfigureAwait(false);

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo("Background initialization completed", "Application"));
        }
    }

    private async ValueTask HandleProtocolActivationAsync(Uri uri, bool isRedirectTo)
    {
        UriBuilder builder = new(uri);

        string category = builder.Host.ToUpperInvariant();
        string action = builder.Path.ToUpperInvariant();

        // string parameter = builder.Query.ToUpperInvariant();
        switch (category)
        {
            case CategoryAchievement:
                {
                    await WaitWindowAsync<MainWindow>().ConfigureAwait(false);
                    switch (action)
                    {
                        case UrlActionImport:
                            {
                                await taskContext.SwitchToMainThreadAsync();

                                INavigationCompletionSource navigationAwaiter = new NavigationExtraData(AchievementViewModel.ImportUIAFFromClipboard);
#pragma warning disable CA1849
                                // We can't await there to navigate to Achievement Page, the Achievement
                                // ViewModel requires the Metadata Service to be initialized.
                                // Which is initialized in there (AppActivation - Initialization) which is after Activation.
                                // Thus await would cause a deadlock.
                                // ReSharper disable once MethodHasAsyncOverload
                                serviceProvider
                                    .GetRequiredService<INavigationService>()
                                    .Navigate<AchievementPage>(navigationAwaiter, true);
#pragma warning restore CA1849
                                break;
                            }
                    }

                    break;
                }

            case CategoryLaunch:
                {
                    string? uid = ParseQueryString(builder.Query).GetValueOrDefault("uid");
                    await HandleLaunchGameActionAutoLaunchAsync(uid, isRedirectTo).ConfigureAwait(false);
                    break;
                }

            default:
                {
                    await HandleLaunchActivationAsync(isRedirectTo).ConfigureAwait(false);
                    break;
                }
        }
    }

#if RELEASE && !IS_ALPHA_BUILD && !IS_CANARY_BUILD
    private async ValueTask ReportMirrorChyanLaunchAsync()
    {
        using HttpClient client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(MirrorChyanClient.ApiClientName);
        await MirrorChyanClient.ReportLaunchAsync(client, XamlApplicationLifetime.ShutdownToken).ConfigureAwait(false);
    }
#endif

    private static Dictionary<string, string?> ParseQueryString(string query)
    {
        Dictionary<string, string?> parameters = new(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(query) || query.Length <= 1)
        {
            return parameters;
        }

        // Skip the leading '?' or '#'
        ReadOnlySpan<char> span = query.AsSpan();
        if (span[0] is '?' or '#')
        {
            span = span[1..];
        }

        while (!span.IsEmpty)
        {
            int ampIndex = span.IndexOf('&');
            ReadOnlySpan<char> pair = ampIndex >= 0 ? span[..ampIndex] : span;

            int eqIndex = pair.IndexOf('=');
            if (eqIndex > 0)
            {
                string key = pair[..eqIndex].ToString();
                string value = eqIndex < pair.Length - 1 ? pair[(eqIndex + 1)..].ToString() : string.Empty;
                parameters[key] = Uri.UnescapeDataString(value);
            }
            else if (eqIndex < 0 && pair.Length > 0)
            {
                parameters[pair.ToString()] = string.Empty;
            }

            span = ampIndex >= 0 ? span[(ampIndex + 1)..] : [];
        }

        return parameters;
    }

    private async ValueTask HandleLaunchActivationAsync(bool isRedirectTo)
    {
        if (isRedirectTo)
        {
            await WaitWindowAsync<MainWindow>().ConfigureAwait(false);
            return;
        }

        // Increase launch times
        LocalSetting.Update(SettingKeys.LaunchTimes, 0, static x => unchecked(x + 1));

        // If the guide is completed, we check if there's any unfulfilled resource category present.
        if (UnsafeLocalSetting.Get(SettingKeys.GuideState, GuideState.Language) >= GuideState.StaticResourceBegin)
        {
            if (serviceProvider.GetRequiredService<StaticResourceOptions>().PreloadResources && StaticResource.IsAnyUnfulfilledCategoryPresent())
            {
                UnsafeLocalSetting.Set(SettingKeys.GuideState, GuideState.StaticResourceBegin);
            }
        }

        if (UnsafeLocalSetting.Get(SettingKeys.GuideState, GuideState.Language) < GuideState.Completed)
        {
            await WaitWindowAsync<GuideWindow>().ConfigureAwait(false);
            return;
        }

        if (Version.Parse(LocalSetting.Update(SettingKeys.LastVersion, "0.0.0.0", $"{HutaoRuntime.Version}")) < HutaoRuntime.Version)
        {
            // Note: If the user close MainWindow too quickly, and then exit app, he will never see the update log again.
            XamlApplicationLifetime.IsFirstRunAfterUpdate = true;
        }

        await WaitWindowAsync<MainWindow>().ConfigureAwait(false);
    }

    private async ValueTask HandleAppNotificationActivationAsync(IReadOnlyDictionary<string, string> arguments, bool isRedirectTo)
    {
        if (arguments.TryGetValue(Action, out string? action))
        {
            if (action is LaunchGame)
            {
                _ = arguments.TryGetValue(Uid, out string? uid);
                await HandleLaunchGameActionAsync(uid).ConfigureAwait(false);
            }
        }
        else
        {
            await HandleLaunchActivationAsync(isRedirectTo).ConfigureAwait(false);
        }
    }

    private async ValueTask<Window?> WaitWindowAsync<TWindow>()
        where TWindow : Window
    {
        await taskContext.SwitchToMainThreadAsync();

        if (currentXamlWindowReference.Window is not { } window)
        {
            try
            {
                window = serviceProvider.GetRequiredService<TWindow>();
            }
            catch (COMException)
            {
                if (XamlApplicationLifetime.Exiting)
                {
                    return default;
                }

                throw;
            }

            currentXamlWindowReference.Window = window;
        }

        window.SwitchTo();
        window.AppWindow?.MoveInZOrderAtTop();
        return window;
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(global::Microsoft.UI.Xaml.FrameworkElement))]
    private async ValueTask WaitForContentLoadedAsync()
    {
        if (currentXamlWindowReference.Window is not { Content: FrameworkElement content })
        {
            return;
        }

        if (content.IsLoaded)
        {
            return;
        }

        TaskCompletionSource tcs = new();
        RoutedEventHandler handler = (_, _) => tcs.TrySetResult();
        content.Loaded += handler;
        await tcs.Task.ConfigureAwait(true);
        content.Loaded -= handler;
    }
}
