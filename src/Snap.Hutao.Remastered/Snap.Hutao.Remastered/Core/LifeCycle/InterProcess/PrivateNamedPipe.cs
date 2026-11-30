// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

public static class PrivateNamedPipe
{
    public const int PrivateVersion = 1;
    public const int FullTrustVersion = 1;
    private const string PrivateNamePrefix = "Snap.Hutao.Remastered.PrivateNamedPipe";

    public static readonly string PrivateName = PrivateNamePrefix + AppDataPaths.InstanceSuffix;
    public const string FullTrustName = "Snap.Hutao.Remastered.PrivateFullTrustNamedPipe";

    internal static bool IsPrivateName(string name)
    {
        return name.Equals(PrivateNamePrefix, StringComparison.Ordinal)
            || (name.Length == PrivateNamePrefix.Length + 25
                && name.StartsWith(PrivateNamePrefix + ".", StringComparison.Ordinal)
                && name.Skip(PrivateNamePrefix.Length + 1).All(char.IsAsciiHexDigit));
    }

    public static string ToastHostNameFor(int appProcessId)
    {
        return $"Snap.Hutao.Remastered.ToastHost.{appProcessId}";
    }
}
