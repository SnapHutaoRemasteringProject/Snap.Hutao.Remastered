// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

public enum CutsceneResourceState
{
    /// <summary>The file is on disk.</summary>
    Present,

    /// <summary>The user removed it; package operations skip it.</summary>
    Removed,

    /// <summary>The file is absent but not removed by the user: the next verify downloads it.</summary>
    Missing,
}
