// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Security.Principal;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

public static class PrivateNamedPipe
{
    public const int PrivateVersion = 1;
    public const int FullTrustVersion = 1;
    private const string PrivateNamePrefix = "Snap.Hutao.Remastered.PrivateNamedPipe";

    public static readonly string PrivateName = PrivateNamePrefix + AppDataPaths.InstanceSuffix;
    public const string FullTrustName = "Snap.Hutao.Remastered.PrivateFullTrustNamedPipe";

    internal static string ActivationName { get; } = StartupPipeName.ForUser(SecurityIdentifiers.CurrentUser.Value, AppDataPaths.InstanceSuffix);

    internal static bool IsActivationName(string name)
    {
        return StartupPipeName.IsForUser(name, SecurityIdentifiers.CurrentUser.Value);
    }

    public static string ToastHostNameFor(int appProcessId)
    {
        return $"Snap.Hutao.Remastered.ToastHost.{appProcessId}";
    }
}
