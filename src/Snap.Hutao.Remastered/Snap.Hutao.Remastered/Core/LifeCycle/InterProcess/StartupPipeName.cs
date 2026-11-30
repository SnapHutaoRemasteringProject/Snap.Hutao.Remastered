// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System;
using System.Linq;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

internal static class StartupPipeName
{
    private const string Prefix = "Snap.Hutao.Remastered.Startup.";
    private const int ProfileHashLength = 24;

    public static string ForUser(string userSid, string profileSuffix)
    {
        return Prefix + userSid + profileSuffix;
    }

    public static bool IsForUser(string name, string userSid)
    {
        string userPipe = ForUser(userSid, string.Empty);
        return name.Equals(userPipe, StringComparison.Ordinal)
            || (name.Length == userPipe.Length + 1 + ProfileHashLength
                && name.StartsWith(userPipe, StringComparison.Ordinal)
                && name[userPipe.Length] == '.'
                && name.Skip(userPipe.Length + 1).All(char.IsAsciiHexDigit));
    }
}
