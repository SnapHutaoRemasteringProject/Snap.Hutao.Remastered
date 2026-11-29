// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Security.Principal;

namespace Snap.Hutao.Remastered.Core.Security.Principal;

public static class SecurityIdentifiers
{
    public static SecurityIdentifier Everyone { get; } = new(WellKnownSidType.WorldSid, null);

    /// <summary>
    /// The sign-in account of the current process. Used as the only mandatory access rule for
    /// private pipes, so another local user cannot write to them.
    /// </summary>
    public static SecurityIdentifier CurrentUser { get; } = GetCurrentUser();

    private static SecurityIdentifier GetCurrentUser()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("The current user has no security identifier.");
    }
}