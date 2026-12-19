// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

public enum CutsceneResourceRequestKind
{
    /// <summary>Delete the files and stop downloading them.</summary>
    Remove,

    /// <summary>Download the files again and stop skipping them.</summary>
    Restore,
}
