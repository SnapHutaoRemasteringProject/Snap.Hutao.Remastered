// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.BetterGenshinImpact;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;
using Snap.Hutao.Remastered.Core.Security.Principal;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;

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
        // medium and keep the DACL open to Everyone. Lowering the label at creation time needs
        // SE_SECURITY_NAME, which only the elevated process holds.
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

        if (shared)
        {
            // Everyone full control, object labeled medium: any process of the signed-in user at
            // the default integrity level can connect and write, including a non-elevated launch.
            pipeSecurity.SetSecurityDescriptorSddlForm("D:(A;;FA;;;WD)S:(ML;;NW;;;ME)");
        }
        else
        {
            pipeSecurity.AddAccessRule(new(SecurityIdentifiers.Everyone, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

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
                    serverStream.Disconnect();
                    if (header.Command is PipePacketCommand.Exit)
                    {
                        messageDispatcher.ExitApplication();
                    }

                    return;
            }
        }
    }
}