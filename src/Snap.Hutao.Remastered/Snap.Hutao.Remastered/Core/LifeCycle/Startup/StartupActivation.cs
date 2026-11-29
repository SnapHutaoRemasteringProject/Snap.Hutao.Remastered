// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Windows.AppLifecycle;

namespace Snap.Hutao.Remastered.Core.LifeCycle.Startup;

/// <summary>
/// Bridges Windows App SDK activation redirections to the application activation pipeline.
/// </summary>
/// <remarks>
/// The event is subscribed as soon as the process owns the instance key, which is before the
/// container and the XAML application exist. Redirections that arrive during that window are
/// queued and drained by <see cref="SetHandler"/> once <see cref="App"/> has launched.
/// Callbacks never run while the queue lock is held: the activation pipeline starts executing
/// synchronously up to its first await.
/// </remarks>
internal static class StartupActivation
{
    private static readonly object SyncRoot = new();
    private static readonly Queue<HutaoActivationArguments> PendingActivations = new();
    private static IAppActivation? handler;
    private static bool attached;

    public static void Attach()
    {
        if (attached)
        {
            return;
        }

        AppInstance.GetCurrent().Activated += OnActivated;
        attached = true;
    }

    public static void Detach()
    {
        if (attached)
        {
            attached = false;

            try
            {
                AppInstance.GetCurrent().Activated -= OnActivated;
            }
            catch (Exception ex)
            {
                SentrySdk.CaptureException(ex);
            }
        }

        lock (SyncRoot)
        {
            handler = null;
            PendingActivations.Clear();
        }
    }

    /// <summary>Connects the activation event to the initialized application.</summary>
    public static void SetHandler(IAppActivation activation)
    {
        HutaoActivationArguments[] pending;
        lock (SyncRoot)
        {
            handler = activation;
            pending = [.. PendingActivations];
            PendingActivations.Clear();
        }

        foreach (HutaoActivationArguments args in pending)
        {
            activation.RedirectedActivate(args);
        }
    }

    private static void OnActivated(object? sender, AppActivationArguments args)
    {
        try
        {
            if (XamlApplicationLifetime.Exiting)
            {
                return;
            }

            HutaoActivationArguments redirected = HutaoActivationArguments.FromAppActivationArguments(args, isRedirected: true);

            IAppActivation? activation;
            lock (SyncRoot)
            {
                activation = handler;
                if (activation is null)
                {
                    PendingActivations.Enqueue(redirected);
                    return;
                }
            }

            activation.RedirectedActivate(redirected);
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
        }
    }
}
