// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Service.Game.FileSystem;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

public interface ICutsceneResourceService
{
    /// <summary>Every cutscene the metadata knows, with its state in this installation.</summary>
    ValueTask<ImmutableArray<CutsceneResource>> GetResourcesAsync(IGameFileSystemView gameFileSystem, CancellationToken token = default);

    /// <summary>
    /// Deletes the files and records them, so no package operation downloads them again.
    /// Returns the paths that could not be deleted; those are left off the list.
    /// </summary>
    ValueTask<ImmutableArray<string>> RemoveAsync(IGameFileSystemView gameFileSystem, IReadOnlyCollection<string> paths);

    /// <summary>Takes the files off the removed list. A verify or restore then downloads them.</summary>
    ValueTask UnmarkRemovedAsync(IGameFileSystemView gameFileSystem, IReadOnlyCollection<string> paths);
}
