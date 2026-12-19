// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

/// <summary>What the user chose in the cutscene manager.</summary>
public sealed class CutsceneResourceRequest
{
    public CutsceneResourceRequest(CutsceneResourceRequestKind kind, ImmutableArray<CutsceneResource> resources)
    {
        Kind = kind;
        Resources = resources;
    }

    public CutsceneResourceRequestKind Kind { get; }

    public ImmutableArray<CutsceneResource> Resources { get; }

    public ImmutableArray<string> Paths { get => [.. Resources.Select(static resource => resource.Path)]; }

    public long TotalSize { get => Resources.Sum(static resource => resource.Size); }
}
