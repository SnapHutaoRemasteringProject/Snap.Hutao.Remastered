// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.LifeCycle;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;
using Snap.Hutao.Remastered.Core.LifeCycle.Startup;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Service.Job;
using RuntimeEnvironment = Snap.Hutao.Remastered.Core.RuntimeEnvironment;
using System.Runtime.CompilerServices;
using WinRT;

[assembly: DisableRuntimeMarshalling]

namespace Snap.Hutao.Remastered;

[SuppressMessage("", "SH001")]
public static partial class Bootstrap
{
    private static readonly ApplicationInitializationCallback AppInitializationCallback = InitializeApp;

    [STAThread]
    private static void Main(string[] args)
    {
        // The notification host is an unelevated helper started by Explorer. It serves toasts on
        // behalf of an elevated instance and forwards their activations back over the private
        // pipe; it must not touch the single-instance state or the XAML application.
        if (ToastNotificationHost.TryRun(args))
        {
            return;
        }

        // Sentry initializes before the redirect so a second instance can report how long
        // handing the activation to the running instance takes. ComWrappers come first because
        // Sentry reads the WebView2 version while configuring its scope.
        ComWrappersSupport.InitializeComWrappers();
        using IDisposable telemetry = LoggerFactoryExtension.InitializeSentry();

        // Headless tile refresh requested by a scheduled task: no XAML, no single-instance
        // registration (the running instance keeps owning the key and refreshes on its own),
        // refresh and exit. Must run before the instance key is claimed.
        if (TileRefreshActivation.IsRequested(args))
        {
            TileRefreshActivation.RunHeadless(args);
            SentrySdk.Flush();
            return;
        }

        using SingleInstanceCoordinator instance = SingleInstanceCoordinator.Acquire(args);

        if (instance.State is SingleInstanceState.Redirected)
        {
            // The secondary process must not run XAML startup or become another instance.
            SentrySdk.Flush();
            return;
        }

        if (instance.State is SingleInstanceState.ExistingInstanceUnreachable)
        {
            // A single instance is demonstrably running but neither handoff channel could reach
            // it. Starting a second process would let two instances write the same database, so
            // report the situation instead.
            StartupPreconditions.ShowExistingInstanceUnreachable();
            SentrySdk.Flush();
            return;
        }

        if (instance.IsOwner)
        {
            // Register before the XAML application exists. Redirections arriving while the
            // container is being constructed are buffered until OnLaunched installs the handler.
            StartupActivation.Attach();
        }

        try
        {
            if (AdministratorRestart.ShouldRestart())
            {
                // Release ownership before the elevated child starts; the child takes the key
                // over. If it cannot be started (for example the UAC prompt is cancelled), keep
                // running here instead of exiting without any window.
                instance.ReleaseOwnership();

                if (AdministratorRestart.TryStart(args))
                {
                    SentrySdk.Flush();
                    Environment.Exit(0);
                    return;
                }

                if (!instance.TryReclaimOwnership(args))
                {
                    // Another launch claimed the released key while the elevation prompt was
                    // open. The activation has been handed to it, or it is unreachable.
                    if (instance.State is SingleInstanceState.ExistingInstanceUnreachable)
                    {
                        StartupPreconditions.ShowExistingInstanceUnreachable();
                    }

                    SentrySdk.Flush();
                    return;
                }

                if (instance.IsOwner)
                {
                    // The key was reclaimed after the restart failed; subscriptions made before
                    // the release must be restored if this process was not the owner initially.
                    StartupActivation.Attach();
                }
            }

            StartupPreconditions.ConfigureProcessEnvironment();
            StartupPreconditions.WarnIfWindowsVersionUnsupported();

            RunApplication();
        }
        finally
        {
            StartupActivation.Detach();

            if (Environment.IsPrivilegedProcess)
            {
                ToastNotificationHostClient.TryShutdown();
            }
        }
    }

    private static void RunApplication()
    {
        // By adding the using statement, we can dispose the injected services when closing
        using (ServiceProvider serviceProvider = DependencyInjection.Initialize(true))
        {
            Thread.CurrentThread.Name = "Snap Hutao Remastered Application Main Thread";

            // Register URL protocol for unpackaged mode
            RuntimeEnvironment.TryRegisterProtocol();

            // Microsoft.UI.Xaml.Settings.XamlOptionalChanges.EnableChange(Microsoft.UI.Xaml.Settings.XamlChangeId.DefaultStyleOptimizations);
            Microsoft.UI.Xaml.Settings.XamlOptionalChanges.EnableChange(Microsoft.UI.Xaml.Settings.XamlChangeId.DeferContextFlyoutInit);
            Microsoft.UI.Xaml.Settings.XamlOptionalChanges.EnableChange(Microsoft.UI.Xaml.Settings.XamlChangeId.IconNoGridOptimization);
            // Microsoft.UI.Xaml.Settings.XamlOptionalChanges.EnableChange(Microsoft.UI.Xaml.Settings.XamlChangeId.OptimizeApplyStyles);

            // If you hit a COMException REGDB_E_CLASSNOTREG (0x80040154) during debugging
            // You can delete bin and obj folder and then rebuild.
            // In a Desktop app this runs a message pump publicly,
            // and does not return until the application shuts down.
            try
            {
                Application.Start(AppInitializationCallback);
            }
            finally
            {
                // Also cover natural dispatcher shutdown and restart paths
                // which do not pass through App.Exit. Cancel before disposing
                // the root container, then join Quartz's bounded shutdown.
                XamlApplicationLifetime.Exiting = true;
                serviceProvider.GetRequiredService<IQuartzService>().ShutdownAsync().GetAwaiter().GetResult();
                XamlApplicationLifetime.Exited = true;
            }
        }

        SentrySdk.Flush();
    }

    private static void InitializeApp(ApplicationInitializationCallbackParams param)
    {
        Gen2GcCallback.Register(() =>
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("Gen2 GC triggered.", "Runtime"));
            return true;
        });

        IServiceProvider serviceProvider = Ioc.Default;

        _ = serviceProvider.GetRequiredService<ITaskContext>();
        _ = serviceProvider.GetRequiredService<App>();
    }
}
