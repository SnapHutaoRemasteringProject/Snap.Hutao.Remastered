// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.IO;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.LifeCycle.Startup;
using Snap.Hutao.Remastered.Core.Logging;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

/// <summary>
/// Elevated-instance side of <see cref="ToastNotificationHost"/>: starts the unelevated host
/// on demand and sends toast payloads to it.
/// </summary>
internal static partial class ToastNotificationHostClient
{
    private const int ConnectTimeoutMilliseconds = 250;
    private const int HostStartTimeoutMilliseconds = 5000;
    private const int HostStartRetryDelayMilliseconds = 100;
    private const int ShutdownConnectTimeoutMilliseconds = 500;
    private const uint CoInitMultithreaded = 0;

    private static readonly object SyncRoot = new();
    private static bool hostStarted;

    /// <summary>Queues the toast for the host, starting it when it is not running yet.</summary>
    public static void Show(ToastNotificationRequest request)
    {
        string pipeName = PrivateNamedPipe.ToastHostNameFor(Environment.ProcessId);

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

        // The host may still be registering; wait off the caller's thread so the UI never
        // blocks on it.
        _ = Task.Run(() => WaitAndSend(pipeName, request));
    }

    public static void TryShutdown()
    {
        string pipeName = PrivateNamedPipe.ToastHostNameFor(Environment.ProcessId);

        try
        {
            using NamedPipeClientStream clientStream = new(".", pipeName, PipeDirection.Out, PipeOptions.WriteThrough);
            clientStream.Connect(ShutdownConnectTimeoutMilliseconds);
            clientStream.WritePacket(PrivateNamedPipe.PrivateVersion, PipePacketType.SessionTermination, PipePacketCommand.ShutdownToastHost);
            clientStream.Flush();
        }
        catch
        {
            // The host is already gone; nothing to clean up.
        }

        TryDeleteShortcut(GetShortcutPath());
    }

    private static void WaitAndSend(string pipeName, ToastNotificationRequest request)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(HostStartTimeoutMilliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (TrySend(pipeName, request))
            {
                return;
            }

            Thread.Sleep(HostStartRetryDelayMilliseconds);
        }

        lock (SyncRoot)
        {
            // Let a later toast start a fresh host; this one did not come up.
            hostStarted = false;
        }

        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError("Toast host did not accept the notification", "Application"));
    }

    private static bool TrySend(string pipeName, ToastNotificationRequest request)
    {
        try
        {
            using NamedPipeClientStream clientStream = new(".", pipeName, PipeDirection.InOut, PipeOptions.WriteThrough);
            clientStream.Connect(ConnectTimeoutMilliseconds);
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

        try
        {
            // Creating the shortcut is a COM operation; a caller that is not the UI thread may
            // not have an apartment yet. Every result is usable: S_OK/S_FALSE initialize it, and
            // RPC_E_CHANGED_MODE means the thread is already initialized as another apartment.
            _ = CoInitializeEx(0, CoInitMultithreaded);

            // Explorer does not forward extra arguments to the executable it opens, so the host
            // arguments are baked into a temporary shortcut and Explorer opens that instead.
            // Explorer runs with the normal user token, which the notification host needs.
            TryDeleteShortcut(shortcutPath);
            FileSystem.CreateLink(
                exePath,
                $"{ToastNotificationHost.CommandLineSwitch} {Environment.ProcessId} \"{PrivateNamedPipe.PrivateName}\" \"{shortcutPath}\"",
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
    }

    private static string GetShortcutPath()
    {
        return Path.Combine(Path.GetTempPath(), $"SnapHutaoToastHost.{Environment.ProcessId}.lnk");
    }

    private static void TryDeleteShortcut(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // The host also deletes the shortcut once it starts.
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint pvReserved, uint dwCoInit);
}
