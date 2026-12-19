// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart.Model;

public sealed class InstalledApplicationPickResult
{
    private InstalledApplicationPickResult(InstalledApplicationPickResultKind kind, string name, string launchTarget)
    {
        Kind = kind;
        Name = name;
        LaunchTarget = launchTarget;
    }

    public static InstalledApplicationPickResult Cancel { get; } = new(InstalledApplicationPickResultKind.Cancel, string.Empty, string.Empty);

    public static InstalledApplicationPickResult Browse { get; } = new(InstalledApplicationPickResultKind.Browse, string.Empty, string.Empty);

    public InstalledApplicationPickResultKind Kind { get; }

    public string Name { get; }

    public string LaunchTarget { get; }

    public static InstalledApplicationPickResult FromApplication(InstalledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        return new(InstalledApplicationPickResultKind.Application, application.Name, application.LaunchTarget);
    }

    public static InstalledApplicationPickResult FromPath(string name, string path)
    {
        return new(InstalledApplicationPickResultKind.Application, name, path);
    }
}
