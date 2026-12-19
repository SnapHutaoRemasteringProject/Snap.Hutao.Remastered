// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Common;
using Snap.Hutao.Remastered.Model.Metadata;

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

/// <summary>One cutscene video of the current installation, as the manager lists it.</summary>
public sealed class CutsceneResource
{
    public required string Path { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    public required string Version { get; init; }

    public required CutsceneTraveler Traveler { get; init; }

    public required long Size { get; init; }

    public required CutsceneResourceState State { get; init; }

    public string SizeText { get => Converters.ToFileSizeString(Size); }

    public string StateText
    {
        get => State switch
        {
            CutsceneResourceState.Present => SH.ServiceGameCutsceneStatePresent,
            CutsceneResourceState.Removed => SH.ServiceGameCutsceneStateRemoved,
            _ => SH.ServiceGameCutsceneStateMissing,
        };
    }
}
