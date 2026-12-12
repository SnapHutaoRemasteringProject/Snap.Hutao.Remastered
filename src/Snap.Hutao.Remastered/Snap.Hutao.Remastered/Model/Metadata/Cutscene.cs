// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

#pragma warning disable CS8618

using Snap.Hutao.Remastered.Model.Primitive;

namespace Snap.Hutao.Remastered.Model.Metadata;

[ProtoContract]
public sealed class Cutscene
{
    [ProtoMember(1)]
    public string Path { get; init; }

    [ProtoMember(2)]
    public long Size { get; init; }

    [ProtoMember(3)]
    public string Md5 { get; init; }

    [ProtoMember(4)]
    public CutsceneTraveler Traveler { get; init; }

    [ProtoMember(5)]
    public QuestId QuestId { get; init; }

    [ProtoMember(6)]
    public ChapterId ChapterId { get; init; }

    [ProtoMember(7)]
    public int VersionMajor { get; init; }

    [ProtoMember(8)]
    public int VersionMinor { get; init; }
}
