// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

#pragma warning disable CS8618

using Snap.Hutao.Remastered.Model.Primitive;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Model.Metadata;

[ProtoContract]
public sealed class Anecdote
{
    [ProtoMember(1)]
    public uint Id { get; init; }

    [ProtoMember(2)]
    public uint NpcId { get; init; }

    [ProtoMember(3)]
    public AvatarId AvatarId { get; init; }

    [ProtoMember(4)]
    public string Name { get; init; }

    [ProtoMember(5)]
    public string? Hint { get; init; }

    [ProtoMember(6)]
    public string Description { get; init; }

    [ProtoMember(7)]
    public AnecdoteType Type { get; init; }

    [ProtoMember(8)]
    public uint SceneId { get; init; }

    [ProtoMember(9)]
    public ImmutableArray<float> Position { get; init; } = [];

    [ProtoMember(10)]
    public ImmutableArray<uint> StoryIds { get; init; } = [];

    [ProtoMember(11)]
    public ImmutableArray<uint> NpcIds { get; init; } = [];

    [ProtoMember(12)]
    public bool IsHidden { get; init; }
}
