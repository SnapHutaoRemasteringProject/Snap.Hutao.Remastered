// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;
using Snap.Hutao.Remastered.Core.Logging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Win32Handle = global::Windows.Win32.Foundation.HANDLE;
using Win32PInvoke = global::Windows.Win32.PInvoke;

namespace Snap.Hutao.Remastered.Core.LifeCycle.Startup;

internal enum SingleInstanceState
{
    /// <summary>This process owns the instance key and must run the application.</summary>
    Owner,

    /// <summary>The activation was handed to the running instance; this process must exit.</summary>
    Redirected,

    /// <summary>Another instance is running, but neither handoff channel could reach it.</summary>
    ExistingInstanceUnreachable,

    /// <summary>The key could not be obtained and nothing was reachable; run as a secondary instance.</summary>
    Secondary,
}

/// <summary>
/// Resolves the single running instance before any XAML or container work.
/// </summary>
/// <remarks>
/// <para>
/// Ownership uses the Windows App SDK key, which atomically elects exactly one owner even when
/// several processes start at the same time. The key is a named mutex plus shared sections
/// created with the owner's default descriptor and integrity level, so a non-elevated launch
/// cannot open the state owned by an elevated instance. Activation handoff therefore falls back
/// to the private pipe, which declares its own descriptor and a medium integrity label.
/// </para>
/// <para>
/// An elevated launch must replace an unelevated owner instead of activating it, so the
/// elevation handoff also runs over the pipe before the redirect is attempted.
/// </para>
/// </remarks>
internal sealed class SingleInstanceCoordinator : IDisposable
{
    private const int RedirectActivationTimeoutMilliseconds = 5000;
    private const int OwnerChannelWaitMilliseconds = 5000;
    private const int OwnerChannelRetryDelayMilliseconds = 250;

    private readonly string instanceKey;
    private AppInstance? keyInstance;

    private SingleInstanceCoordinator(string instanceKey)
    {
        this.instanceKey = instanceKey;
    }

    private enum InstanceKeyProbe
    {
        Owner,
        Exists,
        AccessDenied,
        Unavailable,
    }

    private enum ActivationRedirectResult
    {
        Failed,
        Redirected,
        Unconfirmed,
    }

    public SingleInstanceState State { get; private set; } = SingleInstanceState.Secondary;

    public bool IsOwner => State is SingleInstanceState.Owner;

    public static SingleInstanceCoordinator Acquire(string[] args)
    {
        SingleInstanceCoordinator coordinator = new("Snap.Hutao.Remastered" + AppDataPaths.InstanceSuffix);
        coordinator.Resolve(args);
        return coordinator;
    }

    /// <summary>Releases the key before an elevated child starts; the child takes it over.</summary>
    public void ReleaseOwnership()
    {
        if (!IsOwner)
        {
            return;
        }

        UnregisterKey();
        State = SingleInstanceState.Secondary;
    }

    /// <summary>
    /// Resolves the instance again after an elevated restart did not actually start. Returns
    /// true when this process owns the key and must run the application; false when another
    /// launch claimed the released key and the activation was handed to it (or that instance
    /// is unreachable).
    /// </summary>
    public bool TryReclaimOwnership(string[] args)
    {
        return Resolve(args);
    }

    public void Dispose()
    {
        ReleaseOwnership();
    }

    private bool Resolve(string[] args)
    {
        InstanceKeyProbe probe = ProbeKey(out keyInstance);
        if (probe is InstanceKeyProbe.Owner)
        {
            State = SingleInstanceState.Owner;
            return true;
        }

        // An explicitly elevated restart must replace the unelevated owner. Ask the existing
        // pipe server to shut it down, wait for that process to exit, then claim the freed key.
        if (keyInstance is not null && Environment.IsPrivilegedProcess
            && ElevationInstanceHandoff.TryReplaceUnelevatedInstance(keyInstance.ProcessId))
        {
            probe = ProbeKey(out keyInstance);
            if (probe is InstanceKeyProbe.Owner)
            {
                State = SingleInstanceState.Owner;
                return true;
            }
        }

        using SentrySpanScope redirect = SentrySpanScope.StartTransaction("app.startup.redirect", "app.startup");
        redirect.SetData("startup.has_running_instance", probe is not InstanceKeyProbe.Unavailable);

        if (TryHandOffActivation(args, redirect, out bool inaccessible))
        {
            return IsOwner;
        }

        if (inaccessible)
        {
            State = SingleInstanceState.ExistingInstanceUnreachable;
            return false;
        }

        // An owner exists but its activation channel is not serving yet. This is normal for the
        // first seconds after the owner starts (its pipe server is created after the container),
        // and starting another process in that window would let two instances write the same
        // database. Wait for the channel - or for the owner to exit - instead.
        if (probe is not InstanceKeyProbe.Unavailable && TryWaitForOwner(args, redirect))
        {
            return IsOwner;
        }

        if (probe is InstanceKeyProbe.Unavailable)
        {
            State = SingleInstanceState.Secondary;
            return true;
        }

        State = SingleInstanceState.ExistingInstanceUnreachable;
        return false;
    }

    /// <summary>One redirect attempt; false means the caller must decide whether to wait.</summary>
    private bool TryHandOffActivation(string[] args, SentrySpanScope redirect, out bool inaccessible)
    {
        inaccessible = false;

        if (keyInstance is { } target)
        {
            switch (TryRedirectActivation(target))
            {
                case ActivationRedirectResult.Redirected:
                    State = SingleInstanceState.Redirected;
                    redirect.SetData("startup.redirected", true);
                    return true;

                case ActivationRedirectResult.Unconfirmed:
                    // The SDK redirect may still arrive. Avoid sending it twice and report
                    // that this launch could not confirm delivery.
                    inaccessible = true;
                    return false;
            }
        }

        switch (PrivateNamedPipeClient.TryRedirectActivation(args))
        {
            case PrivatePipeActivationResult.Redirected:
                State = SingleInstanceState.Redirected;
                redirect.SetData("startup.redirected", true);
                return true;

            case PrivatePipeActivationResult.Inaccessible:
            case PrivatePipeActivationResult.Unconfirmed:
                inaccessible = true;
                break;

            case PrivatePipeActivationResult.TookOver:
                if (ProbeKey(out keyInstance) is InstanceKeyProbe.Owner)
                {
                    State = SingleInstanceState.Owner;
                    redirect.SetData("startup.redirected", false);
                    return true;
                }

                break;
        }

        redirect.SetData("startup.redirected", false);
        return false;
    }

    /// <summary>
    /// Waits for the known owner's pipe to start serving, re-probing the key so a dead owner
    /// turns this process into the owner instead of leaving it stuck.
    /// </summary>
    private bool TryWaitForOwner(string[] args, SentrySpanScope redirect)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(OwnerChannelWaitMilliseconds);

        while (DateTime.UtcNow < deadline)
        {
            if (ProbeKey(out keyInstance) is InstanceKeyProbe.Owner)
            {
                State = SingleInstanceState.Owner;
                return true;
            }

            switch (PrivateNamedPipeClient.TryRedirectActivation(args))
            {
                case PrivatePipeActivationResult.Redirected:
                    State = SingleInstanceState.Redirected;
                    redirect.SetData("startup.redirected", true);
                    return true;

                case PrivatePipeActivationResult.Inaccessible:
                case PrivatePipeActivationResult.Unconfirmed:
                    State = SingleInstanceState.ExistingInstanceUnreachable;
                    return true;

                case PrivatePipeActivationResult.TookOver:
                    if (ProbeKey(out keyInstance) is InstanceKeyProbe.Owner)
                    {
                        State = SingleInstanceState.Owner;
                        return true;
                    }

                    break;
            }

            Thread.Sleep(OwnerChannelRetryDelayMilliseconds);
        }

        return false;
    }

    private InstanceKeyProbe ProbeKey(out AppInstance? instance)
    {
        try
        {
            instance = AppInstance.FindOrRegisterForKey(instanceKey);
            return instance?.IsCurrent is true ? InstanceKeyProbe.Owner : InstanceKeyProbe.Exists;
        }
        catch (Exception ex)
        {
            instance = null;

            // E_ACCESSDENIED is the expected cross-integrity result: the key state is owned by a
            // process at a higher integrity level, so an owner does exist.
            bool accessDenied = ex is UnauthorizedAccessException
                || (ex is COMException { HResult: unchecked((int)0x80070005) });

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo($"AppInstance key unavailable: {ex.GetType().Name}", "Application"));
            if (!accessDenied)
            {
                SentrySdk.CaptureException(ex);
            }

            return accessDenied ? InstanceKeyProbe.AccessDenied : InstanceKeyProbe.Unavailable;
        }
    }

    private void UnregisterKey()
    {
        try
        {
            AppInstance.GetCurrent().UnregisterKey();
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
        }
    }

    private static ActivationRedirectResult TryRedirectActivation(AppInstance target)
    {
        AppActivationArguments activatedArgs;
        try
        {
            // For packaged toast activations, register before reading activation arguments so
            // the SDK can identify the notification activation correctly.
            if (RuntimeEnvironment.IsPackaged)
            {
                try
                {
                    AppNotificationManager.Default.Register();
                }
                catch (Exception ex)
                {
                    // Failed notification registration must not prevent the redirection of
                    // ordinary launches or URI activations.
                    SentrySdk.CaptureException(ex);
                }
            }

            activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
            return ActivationRedirectResult.Failed;
        }

        // Main is STA. Block with a COM-aware wait rather than synchronously waiting on a
        // WinRT async operation on the STA, which can deadlock. The wait is bounded so a
        // crashed target cannot leave this process running forever with no window.
        ManualResetEvent completed = new(false);

        // The worker and the waiter both use the event; the last one to finish disposes it.
        // Disposing it at the end of this method would race with a still-running worker.
        int references = 2;
        bool redirected = false;

        _ = Task.Run(async () =>
        {
            try
            {
                await target.RedirectActivationToAsync(activatedArgs);
                Volatile.Write(ref redirected, true);
            }
            catch (Exception ex)
            {
                SentrySdk.CaptureException(ex);
            }
            finally
            {
                completed.Set();
                if (Interlocked.Decrement(ref references) is 0)
                {
                    completed.Dispose();
                }
            }
        });

        Win32Handle eventHandle = new(completed.SafeWaitHandle.DangerousGetHandle());
        int hr = Win32PInvoke.CoWaitForMultipleHandles(0, RedirectActivationTimeoutMilliseconds, [eventHandle], out _).Value;
        if (Interlocked.Decrement(ref references) is 0)
        {
            completed.Dispose();
        }

        if (hr < 0)
        {
            if (!IsOwnerAlive(target))
            {
                // The pending redirect can no longer be delivered; the caller may use the pipe.
                SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError($"Activation redirect failed: 0x{hr:X8}", "Application"));
                return ActivationRedirectResult.Failed;
            }

            // The operation can finish later, even though this wait did not confirm it.
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo($"Activation redirect did not complete in time: 0x{hr:X8}", "Application"));
            return ActivationRedirectResult.Unconfirmed;
        }

        return Volatile.Read(ref redirected) ? ActivationRedirectResult.Redirected : ActivationRedirectResult.Failed;
    }

    private static bool IsOwnerAlive(AppInstance target)
    {
        try
        {
            using Process process = Process.GetProcessById((int)target.ProcessId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // The owner may be inaccessible; assume it is alive so the activation is not
            // delivered a second time over another channel.
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo($"Could not inspect the owner process: {ex.GetType().Name}", "Application"));
            return true;
        }
    }
}
