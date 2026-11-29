// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.BetterGenshinImpact;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.Security.Principal;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

[Service(ServiceLifetime.Singleton)]
public sealed partial class PrivateNamedPipeServer : IDisposable
{
    private readonly BetterGenshinImpactNamedPipeServer betterGenshinImpactNamedPipeServer;
    private readonly PrivateNamedPipeMessageDispatcher messageDispatcher;
    private readonly ILogger<PrivateNamedPipeServer> logger;

    private readonly NamedPipeServerStream serverStream = CreatePipeServerStream();
    private readonly CancellationTokenSource serverTokenSource = new();
    private readonly AsyncLock serverLock = new();

    [GeneratedConstructor]
    public partial PrivateNamedPipeServer(IServiceProvider serviceProvider);

    public void Dispose()
    {
        serverTokenSource.Cancel();
        using AsyncLock.Releaser discard = serverLock.LockAsync().GetAwaiter().GetResult();
        serverTokenSource.Dispose();
        serverStream.Dispose();
    }

    public void Start()
    {
        RunAsync().SafeForget();
    }

    private static NamedPipeServerStream CreatePipeServerStream()
    {
        // The pipe has to serve a non-elevated launch that redirects to an elevated instance.
        // A default descriptor is labeled with the creating process' integrity level, and the
        // mandatory no-write-up policy then denies that non-elevated client, so label the pipe
        // medium and grant its DACL to the current user. Lowering the label at creation time
        // needs SE_SECURITY_NAME, which only the elevated process holds.
        using (SeSecurityPrivilegeScope? privilege = Environment.IsPrivilegedProcess ? SeSecurityPrivilegeScope.TryEnable() : null)
        {
            try
            {
                return NamedPipeServerStreamAcl.Create(
                    PrivateNamedPipe.PrivateName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.WriteThrough,
                    0,
                    0,
                    CreatePipeSecurity(shared: privilege is not null));
            }
            catch (Exception ex) when (privilege is not null)
            {
                // The label could not be applied; keep the pipe usable within one integrity
                // level instead of failing startup.
                SentrySdk.CaptureException(ex);
                return NamedPipeServerStreamAcl.Create(
                    PrivateNamedPipe.PrivateName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.WriteThrough,
                    0,
                    0,
                    CreatePipeSecurity(shared: false));
            }
        }
    }

    private static PipeSecurity CreatePipeSecurity(bool shared)
    {
        PipeSecurity pipeSecurity = new();

        // Only processes of the signed-in account may talk to this pipe. Elevation keeps the
        // same user SID, so a non-elevated launch can still reach an elevated instance, while
        // another local user can no longer write to it.
        string userSid = SecurityIdentifiers.CurrentUser.Value;
        pipeSecurity.SetSecurityDescriptorSddlForm(shared
            ? $"D:(A;;FA;;;{userSid})S:(ML;;NW;;;ME)"
            : $"D:(A;;FA;;;{userSid})");

        return pipeSecurity;
    }

    private async ValueTask RunAsync()
    {
        using (await serverLock.LockAsync().ConfigureAwait(false))
        {
            while (!serverTokenSource.IsCancellationRequested)
            {
                try
                {
                    await serverStream.WaitForConnectionAsync(serverTokenSource.Token).ConfigureAwait(false);
                    logger.LogInformation("Pipe session created");
                    await RunPacketSession(serverStream, serverTokenSource.Token).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    try
                    {
                        serverStream.Disconnect();
                    }
                    catch
                    {
                        // Ignored
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async ValueTask RunPacketSession(NamedPipeServerStream serverStream, CancellationToken token)
    {
        while (serverStream.IsConnected && !token.IsCancellationRequested)
        {
            serverStream.ReadPacket(out PipePacketHeader header);
            switch (header.Type, header.Command)
            {
                case (PipePacketType.Request, PipePacketCommand.RequestElevationStatus):
                    // Report the actual token elevation, not OverrideElevationRequirement.
                    ElevationStatusResponse resp = new(Environment.IsPrivilegedProcess, Environment.ProcessId);
                    serverStream.WritePacketWithJsonContent(PrivateNamedPipe.PrivateVersion, PipePacketType.Response, PipePacketCommand.ResponseElevationStatus, resp);
                    serverStream.Flush();
                    break;

                case (PipePacketType.Request, PipePacketCommand.RedirectActivation):
                    HutaoActivationArguments? hutaoArgs = serverStream.ReadJsonContent<HutaoActivationArguments>(in header);
                    messageDispatcher.RedirectedActivation(hutaoArgs);
                    break;

                case (PipePacketType.Request, PipePacketCommand.BetterGenshinImpactToSnapHutaoRequest):
                    PipeRequest<JsonElement>? request = serverStream.ReadJsonContent<PipeRequest<JsonElement>>(in header);
                    PipeResponse response = await betterGenshinImpactNamedPipeServer.DispatchRequest(request).ConfigureAwait(false);
                    serverStream.WritePacketWithJsonResponse(PrivateNamedPipe.PrivateVersion, PipePacketType.Response, PipePacketCommand.SnapHutaoToBetterGenshinImpactResponse, response);
                    serverStream.Flush();
                    break;

                case (PipePacketType.SessionTermination, _):
                {
                    bool exitRequested = header.Command is PipePacketCommand.Exit && IsTrustedExitClient(serverStream);
                    serverStream.Disconnect();
                    if (exitRequested)
                    {
                        messageDispatcher.ExitApplication();
                    }

                    return;
                }
            }
        }
    }

    private static bool IsTrustedExitClient(NamedPipeServerStream serverStream)
    {
        // An elevated instance is never replaced over the pipe: only an unelevated owner
        // yields to an elevated launch, so a request to exit an elevated process is never
        // legitimate.
        if (Environment.IsPrivilegedProcess)
        {
            return false;
        }

        try
        {
            // Impersonation is based on data already read from the pipe, so this is valid
            // after the packet header above. Compare the client SID, not a user name.
            SecurityIdentifier currentUser = SecurityIdentifiers.CurrentUser;
            bool trusted = false;
            serverStream.RunAsClient(() =>
            {
                using WindowsIdentity client = WindowsIdentity.GetCurrent();
                trusted = client.User is { } clientSid && currentUser.Equals(clientSid);
            });

            return trusted;
        }
        catch (Exception ex)
        {
            // Without the client's identity the request is not trusted.
            SentrySdk.CaptureException(ex);
            return false;
        }
    }
}