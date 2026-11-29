// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Metadata.Provider.Proto;

/// <summary>
/// Result of refreshing the local bundle against its source.
/// </summary>
/// <param name="Path">The usable local bundle path, or null when no bundle is available.</param>
/// <param name="Downloaded">
/// True when the file was replaced by a new download. False for an unchanged (for example
/// <c>304 Not Modified</c>) or override bundle.
/// </param>
public readonly record struct MetadataBundleSyncResult(string? Path, bool Downloaded);
