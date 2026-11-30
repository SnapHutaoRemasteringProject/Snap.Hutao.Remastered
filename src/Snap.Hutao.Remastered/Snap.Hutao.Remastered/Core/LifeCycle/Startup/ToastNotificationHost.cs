// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Windows.AppNotifications;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.Security.Principal;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using WinRT;

namespace Snap.Hutao.Remastered.Core.LifeCycle.Startup;

/// <summary>
/// Persistent unelevated notification host for an elevated application instance.
/// </summary>
/// <remarks>
/// <para>
/// The app notification API refuses to work in an elevated process, so an elevated instance
/// cannot show or receive toasts itself. This host is started through Explorer (normal user
/// token), registers once, and stays alive for the lifetime of the elevated instance.
/// </para>
/// <para>
/// The host subscribes to <see cref="AppNotificationManager.NotificationInvoked"/> before it
/// registers. The SDK then registers its COM activator with <c>REGCLS_MULTIPLEUSE</c> and
/// delivers every click to this running process; registering without a handler would make the
/// platform start a new process for each activation instead. Clicks are forwarded to the
/// elevated instance over the private pipe, which is the only channel that crosses the
/// integrity level boundary.
/// </para>
/// </remarks>
internal static class ToastNotificationHost
{
    public const string CommandLineSwitch = "--toast-host";

    private static string privatePipeName = string.Empty;

    /// <summary>Returns true when this process was started as the notification host.</summary>
    public static bool TryRun(string[] args)
    {
        int index = Array.IndexOf(args, CommandLineSwitch);
        if (index < 0)
        {
            return false;
        }

        if (Environment.IsPrivilegedProcess || index + 2 >= args.Length
            || !int.TryParse(args[index + 1], out int appProcessId)
            || appProcessId <= 0
            || !IsApplicationProcess(appProcessId)
            || !PrivateNamedPipe.IsActivationName(args[index + 2]))
        {
            return true;
        }

        privatePipeName = args[index + 2];
        DeleteLaunchShortcut(GetShortcutPath(appProcessId));
        Run(appProcessId);
        return true;
    }

    internal static string GetShortcutPath(int processId)
    {
        return Path.Combine(Path.GetTempPath(), $"SnapHutaoToastHost.{processId}.lnk");
    }

    private static void DeleteLaunchShortcut(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            // The app also deletes it on shutdown; the shortcut is only needed to start us.
            Trace.WriteLine($"Toast host could not delete its launch shortcut: {ex.Message}");
        }
    }

    private static bool IsApplicationProcess(int appProcessId)
    {
        try
        {
            using Process process = Process.GetProcessById(appProcessId);
            return string.Equals(process.ProcessName, Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static void Run(int appProcessId)
    {
        try
        {
            RunCore(appProcessId);
        }
        catch (Exception ex)
        {
            // The host is a helper process; it must never surface a crash dialog.
            Trace.WriteLine($"Toast host failed: {ex}");
        }
    }

    private static void RunCore(int appProcessId)
    {
        ComWrappersSupport.InitializeComWrappers();

        NamedPipeServerStream server;
        try
        {
            server = CreateServer(PrivateNamedPipe.ToastHostNameFor(appProcessId));
        }
        catch (IOException)
        {
            // A host is already serving this app instance; the pipe allows one instance.
            return;
        }

        using (server)
        {
            try
            {
                // Handlers must exist before Register, see the type remarks.
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                AppNotificationManager.Default.Register(DisplayName, IconUri);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Toast host could not register notifications: {ex.Message}");
                return;
            }

            Thread watcher = new(() => WatchAppProcess(appProcessId)) { IsBackground = true };
            watcher.Start();

            Serve(server);
        }
    }

    private static NamedPipeServerStream CreateServer(string pipeName)
    {
        // Only the signed-in user may send a toast or stop the host; the elevated app connects
        // with the same user SID.
        PipeSecurity pipeSecurity = new();
        pipeSecurity.SetOwner(SecurityIdentifiers.CurrentUser);
        pipeSecurity.AddAccessRule(new(SecurityIdentifiers.CurrentUser, PipeAccessRights.FullControl, AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.None,
            0,
            0,
            pipeSecurity);
    }

    private static void Serve(NamedPipeServerStream server)
    {
        while (true)
        {
            try
            {
                server.WaitForConnection();
                server.ReadPacket(out PipePacketHeader header);

                if (header.Command is PipePacketCommand.ShutdownToastHost)
                {
                    return;
                }

                if (header.Command is not PipePacketCommand.ShowToast)
                {
                    continue;
                }

                ToastNotificationRequest? request = server.ReadJsonContent<ToastNotificationRequest>(in header);
                if (request is not null)
                {
                    Show(request);
                }
            }
            catch (Exception ex)
            {
                // A malformed or interrupted session must not take the host down: the next
                // toast and the next click still have to work. Back off so a permanently
                // broken stream cannot spin the loop.
                Trace.WriteLine($"Toast host session failed: {ex.Message}");
                Thread.Sleep(250);
            }
            finally
            {
                try
                {
                    server.Disconnect();
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"Toast host could not disconnect: {ex.Message}");
                }
            }
        }
    }

    private static void Show(ToastNotificationRequest request)
    {
        try
        {
            AppNotification notification = new(request.RawXml)
            {
                SuppressDisplay = request.SuppressDisplay,
            };
            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Toast host could not show the notification: {ex.Message}");
        }
    }

    private static void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        // Copy the WinRT maps on the callback thread; the forward runs on the thread pool and
        // the arguments object is not guaranteed to cross apartments.
        Dictionary<string, string> arguments = new(args.Arguments);
        Dictionary<string, string> userInput = new(args.UserInput);

        HutaoActivationArguments activation = new()
        {
            Kind = HutaoActivationKind.AppNotification,
            IsRedirectTo = true,
            LaunchActivatedArguments = args.Argument,
            AppNotificationActivatedArguments = arguments,
            AppNotificationActivatedUserInput = userInput,
        };

        string pipeName = privatePipeName;
        _ = Task.Run(() => PrivateNamedPipeClient.TrySendActivation(pipeName, activation));
    }

    private static void WatchAppProcess(int appProcessId)
    {
        try
        {
            using Process process = Process.GetProcessById(appProcessId);
            process.WaitForExit();
        }
        catch (ArgumentException)
        {
            // The app is already gone.
        }
        catch (Exception ex)
        {
            // The elevated app may deny the handle; it also sends an explicit shutdown when it
            // exits, so keep serving instead of exiting early.
            Trace.WriteLine($"Toast host could not watch the app process: {ex.Message}");
            return;
        }

        Environment.Exit(0);
    }

    private static string DisplayName
    {
        get
        {
#if DEBUG
            return "Snap Hutao Remastered Dev";
#else
            return "Snap Hutao Remastered";
#endif
        }
    }

    private static Uri IconUri
    {
        get
        {
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.ico");
            return new Uri(iconPath);
        }
    }
}
