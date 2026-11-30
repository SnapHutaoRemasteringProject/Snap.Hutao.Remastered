// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.IO;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.LifeCycle.Startup;
using Snap.Hutao.Remastered.Core.Logging;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using Windows.Win32;
using Windows.Win32.System.Com;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

/// <summary>
/// Elevated-instance side of <see cref="ToastNotificationHost"/>: starts the unelevated host
/// on demand and sends toast payloads to it.
/// </summary>
internal static class ToastNotificationHostClient
{
    private const int ConnectTimeoutMilliseconds = 250;
    private const int HostStartTimeoutMilliseconds = 5000;
    private const int HostStartRetryDelayMilliseconds = 100;
    private const int ShutdownConnectTimeoutMilliseconds = 500;

    private static readonly object SyncRoot = new();
    private static bool hostStarted;

    /// <summary>Queues the toast for the host, starting it when it is not running yet.</summary>
    public static void Show(ToastNotificationRequest request)
    {
        string pipeName = PrivateNamedPipe.ToastHostNameFor(Environment.ProcessId);

        // Pipe connects and host startup can each wait for hundreds of milliseconds. Queue the
        // whole exchange so a caller on the UI thread never blocks on a missing host.
        _ = Task.Run(() => ShowCore(pipeName, request));
    }

    public static void TryShutdown()
    {
        string pipeName = PrivateNamedPipe.ToastHostNameFor(Environment.ProcessId);

        try
        {
            using NamedPipeClientStream clientStream = new(".", pipeName, PipeDirection.Out, PipeOptions.WriteThrough, TokenImpersonationLevel.Identification);
            clientStream.Connect(ShutdownConnectTimeoutMilliseconds);
            PrivateNamedPipe.VerifyCurrentUserServer(clientStream);
            clientStream.WritePacket(PrivateNamedPipe.PrivateVersion, PipePacketType.SessionTermination, PipePacketCommand.ShutdownToastHost);
            clientStream.Flush();
        }
        catch (TimeoutException)
        {
            // The host is not running; nothing to clean up.
        }
        catch (Exception ex)
        {
            // The host exited while the shutdown was written, or the pipe is not ours.
            SentrySdk.CaptureException(ex);
        }

        TryDeleteShortcut(GetShortcutPath());
    }

    private static void ShowCore(string pipeName, ToastNotificationRequest request)
    {
        try
        {
            if (TrySend(pipeName, request))
            {
                return;
            }

            lock (SyncRoot)
            {
                if (TrySend(pipeName, request))
                {
                    return;
                }

                if (!hostStarted)
                {
                    if (!TryStartHost())
                    {
                        return;
                    }

                    hostStarted = true;
                }
            }

            // The host may still be registering; wait for it here, off the caller's thread.
            WaitAndSend(pipeName, request);
        }
        catch (Exception ex)
        {
            // The work runs in the background, so an unhandled exception would be unobserved.
            SentrySdk.CaptureException(ex);
        }
    }

    private static void WaitAndSend(string pipeName, ToastNotificationRequest request)
    {
        if (TryWaitAndSend(pipeName, request))
        {
            return;
        }

        // The host started earlier has exited (or never came up). Start a replacement and
        // resend this notification instead of dropping it and waiting for a later one.
        lock (SyncRoot)
        {
            hostStarted = false;
            if (!TryStartHost())
            {
                SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError("Toast host could not be restarted", "Application"));
                return;
            }

            hostStarted = true;
        }

        if (!TryWaitAndSend(pipeName, request))
        {
            lock (SyncRoot)
            {
                hostStarted = false;
            }

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError("Toast host did not accept the notification", "Application"));
        }
    }

    private static bool TryWaitAndSend(string pipeName, ToastNotificationRequest request)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(HostStartTimeoutMilliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (TrySend(pipeName, request))
            {
                return true;
            }

            Thread.Sleep(HostStartRetryDelayMilliseconds);
        }

        return false;
    }

    private static bool TrySend(string pipeName, ToastNotificationRequest request)
    {
        try
        {
            using NamedPipeClientStream clientStream = new(".", pipeName, PipeDirection.InOut, PipeOptions.WriteThrough, TokenImpersonationLevel.Identification);
            clientStream.Connect(ConnectTimeoutMilliseconds);
            PrivateNamedPipe.VerifyCurrentUserServer(clientStream);
            clientStream.WritePacketWithJsonContent(PrivateNamedPipe.PrivateVersion, PipePacketType.Request, PipePacketCommand.ShowToast, request);
            clientStream.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryStartHost()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
        {
            return false;
        }

        string shortcutPath = GetShortcutPath();
        bool comInitialized = false;

        try
        {
            // Creating the shortcut is a COM operation; a caller that is not the UI thread may
            // not have an apartment yet. Every result is usable: S_OK/S_FALSE initialize it, and
            // RPC_E_CHANGED_MODE means the thread is already initialized as another apartment.
            comInitialized = PInvoke.CoInitializeEx(COINIT.COINIT_MULTITHREADED).Value >= 0;

            // Explorer does not forward extra arguments to the executable it opens, so the host
            // arguments are baked into a temporary shortcut and Explorer opens that instead.
            // Explorer runs with the normal user token, which the notification host needs.
            TryDeleteShortcut(shortcutPath);
            FileSystem.CreateLink(
                exePath,
                $"{ToastNotificationHost.CommandLineSwitch} {Environment.ProcessId} \"{PrivateNamedPipe.ActivationName}\"",
                Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.ico"),
                shortcutPath);

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{shortcutPath}\"",
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
            TryDeleteShortcut(shortcutPath);
            return false;
        }
        finally
        {
            if (comInitialized)
            {
                PInvoke.CoUninitialize();
            }
        }
    }

    private static string GetShortcutPath()
    {
        return ToastNotificationHost.GetShortcutPath(Environment.ProcessId);
    }

    private static void TryDeleteShortcut(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cleanup stays best effort: the host also deletes the shortcut once it starts.
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError($"Toast host shortcut could not be deleted: {ex.GetType().Name}", "Application"));
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
        }
    }
}
