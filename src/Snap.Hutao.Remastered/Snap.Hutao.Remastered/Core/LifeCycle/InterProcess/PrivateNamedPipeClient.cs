// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.Logging;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

internal enum PrivatePipeActivationResult
{
    /// <summary>No instance is listening on the private pipe (or it could not be used).</summary>
    Unavailable,

    /// <summary>
    /// An instance exists but its pipe denied access. This happens when the pipe was created by
    /// an elevated instance without the medium integrity label (an older version).
    /// </summary>
    Inaccessible,

    /// <summary>The request was sent but the owner did not confirm the handoff.</summary>
    Unconfirmed,

    /// <summary>The activation was handed to the running instance; this process must exit.</summary>
    Redirected,

    /// <summary>The unelevated owner was asked to exit; this process must continue as the new owner.</summary>
    TookOver,
}

/// <summary>
/// Early startup client of <see cref="PrivateNamedPipeServer"/>. Windows App SDK activation
/// redirection cannot cross an integrity level boundary: the instance key is a named mutex
/// plus shared sections created with the creating process' default descriptor and integrity
/// level, so a non-elevated launch cannot even enumerate (let alone redirect to) an elevated
/// instance. The private pipe is created with an explicit descriptor and a medium integrity
/// label, which makes it the only channel for that direction.
/// </summary>
internal static class PrivateNamedPipeClient
{
    private const int ConnectTimeoutMilliseconds = 2000;
    private const int ExitWaitMilliseconds = 30000;
    private const int ActivationRetryDelayMilliseconds = 250;
    private const int ActivationSendAttempts = 20;

    public static PrivatePipeActivationResult TryRedirectActivation(string[] args)
    {
        HutaoActivationArguments hutaoArgs = HutaoActivationArguments.FromCommandLine(args, isRedirected: true);

        using SentrySpanScope span = SentrySpanScope.StartOperation("pipe.redirect_activation", "app.activation");
        span.SetData("activation.kind", hutaoArgs.Kind.ToString());
        bool activationSent = false;

        try
        {
            using NamedPipeClientStream clientStream = new(".", PrivateNamedPipe.ActivationName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.WriteThrough, TokenImpersonationLevel.Identification);
            clientStream.Connect(ConnectTimeoutMilliseconds);
            PrivateNamedPipe.VerifyCurrentUserServer(clientStream);
            span.SetData("pipe.connected", true);

            clientStream.WritePacket(PrivateNamedPipe.PrivateVersion, PipePacketType.Request, PipePacketCommand.RequestElevationStatus);
            clientStream.Flush();

            using CancellationTokenSource statusTimeout = new(TimeSpan.FromSeconds(2));
            (PipePacketHeader header, ElevationStatusResponse? response) = clientStream
                .ReadPacketAsync<ElevationStatusResponse>(4096, statusTimeout.Token).AsTask().GetAwaiter().GetResult();
            if (header.Version != PrivateNamedPipe.PrivateVersion
                || header.Type is not PipePacketType.Response
                || header.Command is not PipePacketCommand.ResponseElevationStatus
                || response is null
                || response.ProcessId <= 0)
            {
                span.SetData("pipe.status", "invalid");
                return PrivatePipeActivationResult.Unavailable;
            }

            span.SetData("pipe.peer_elevated", response.IsElevated);

            // An elevated launch must replace the unelevated instance instead of activating it,
            // exactly like ElevationInstanceHandoff does for the AppInstance key owner.
            if (Environment.IsPrivilegedProcess && !response.IsElevated)
            {
                clientStream.WritePacket(PrivateNamedPipe.PrivateVersion, PipePacketType.SessionTermination, PipePacketCommand.Exit);
                clientStream.Flush();
                bool exited = WaitForProcessExit(response.ProcessId);
                span.SetData("pipe.previous_instance_terminated", exited);
                return exited ? PrivatePipeActivationResult.TookOver : PrivatePipeActivationResult.Unconfirmed;
            }

            activationSent = true;
            bool accepted = SendActivation(clientStream, hutaoArgs);
            span.SetData("pipe.redirected", accepted);
            return accepted ? PrivatePipeActivationResult.Redirected : PrivatePipeActivationResult.Unconfirmed;
        }
        catch (Exception ex)
        {
            // TimeoutException: nothing is listening. UnauthorizedAccessException: the pipe is
            // owned by an elevated instance and was created without the medium integrity label
            // (for example by an older version). Neither case may prevent startup.
            span.SetData("pipe.error", ex.GetType().Name);

            // A missing acknowledgement leaves delivery uncertain. Resending may handle the
            // same activation twice if only the reply was lost.
            if (activationSent)
            {
                SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo("Private pipe did not confirm activation", "Application"));
                return PrivatePipeActivationResult.Unconfirmed;
            }

            if (ex is UnauthorizedAccessException)
            {
                // An instance exists, but this process may not talk to it.
                SentrySdk.CaptureException(ex);
                return PrivatePipeActivationResult.Inaccessible;
            }

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateInfo($"Private pipe redirect unavailable: {ex.GetType().Name}", "Application"));
            return PrivatePipeActivationResult.Unavailable;
        }
    }

    /// <summary>
    /// Sends a prepared activation to the running instance. Used by the notification host,
    /// which already holds the activation arguments in process and only has the private pipe
    /// at hand.
    /// </summary>
    public static bool TrySendActivation(string pipeName, HutaoActivationArguments args)
    {
        for (int attempt = 0; attempt < ActivationSendAttempts; attempt++)
        {
            try
            {
                using NamedPipeClientStream clientStream = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.WriteThrough, TokenImpersonationLevel.Identification);
                clientStream.Connect(ConnectTimeoutMilliseconds);
                PrivateNamedPipe.VerifyCurrentUserServer(clientStream);
                return SendActivation(clientStream, args);
            }
            catch (TimeoutException)
            {
                // The running instance's pipe is not serving yet (startup) or is busy with
                // another redirect; retry briefly instead of dropping the activation.
                Thread.Sleep(ActivationRetryDelayMilliseconds);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                SentrySdk.CaptureException(ex);
                return false;
            }
        }

        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateError("Activation could not be handed to the running instance", "Application"));
        return false;
    }

    private static bool SendActivation(NamedPipeClientStream stream, HutaoActivationArguments args)
    {
        stream.WritePacketWithJsonContent(PrivateNamedPipe.PrivateVersion, PipePacketType.Request, PipePacketCommand.RedirectActivation, args);
        stream.Flush();

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(2));
        PipePacketHeader reply = stream.ReadPacketHeaderAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
        return reply is
        {
            Version: PrivateNamedPipe.PrivateVersion,
            Type: PipePacketType.Response,
            Command: PipePacketCommand.ActivationAccepted,
            ContentLength: 0,
        };
    }

    private static bool WaitForProcessExit(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return process.WaitForExit(ExitWaitMilliseconds);
        }
        catch (ArgumentException)
        {
            // The process exited between reporting its PID and being opened.
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            SentrySdk.CaptureException(ex);
            return false;
        }
    }
}
