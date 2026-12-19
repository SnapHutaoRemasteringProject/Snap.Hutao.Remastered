// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Model.Metadata;

[ProtoContract]
public sealed class BeyondOutfitMembership
{
    [ProtoMember(1)]
    public int Id { get; init; }

    [ProtoMember(2)]
    public ImmutableArray<BeyondOutfitUnit> Units { get; init; } = [];
}

[ProtoContract]
public sealed class BeyondOutfitUnit
{
    [ProtoMember(1)]
    public int CostumeId { get; init; }

    [JsonIgnore]
    [ProtoMember(2)]
    public ImmutableArray<BeyondOutfitSlotOption> SlotOptionItems { get; init; } = [];

    [JsonPropertyName("SlotOptions")]
    public string[][] SlotOptions
    {
        get => [.. SlotOptionItems.Select(static option => option.Slots.ToArray())];
        init => SlotOptionItems = [.. (value ?? []).Select(static slots => new BeyondOutfitSlotOption { Slots = [.. slots ?? []] })];
    }
}

[ProtoContract]
public sealed class BeyondOutfitSlotOption
{
    [ProtoMember(1)]
    public ImmutableArray<string> Slots { get; init; } = [];
}
