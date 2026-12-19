// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart.Model;

public sealed class InstalledApplication
{
    public InstalledApplication(string name, string launchTarget, InstalledApplicationKind kind, byte[]? iconData = null)
    {
        Name = name;
        LaunchTarget = launchTarget;
        Kind = kind;
        IconData = iconData;
    }

    public string Name { get; }

    public string LaunchTarget { get; }

    public InstalledApplicationKind Kind { get; }

    public byte[]? IconData { get; }
}
