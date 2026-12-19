// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using Snap.Hutao.Remastered.Model.Metadata.Tower;
using Snap.Hutao.Remastered.Model;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.GameRecord.SpiralAbyss;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.ViewModel.SpiralAbyss;

public sealed partial class BattleView : ObservableObject
{
    private BattleView(TowerLevel towerLevel, uint battleIndex, SpiralAbyssMetadataContext context)
    {
        IndexValue = battleIndex;
        Gadget = battleIndex switch
        {
            1U => towerLevel.FirstGadget,
            2U => towerLevel.SecondGadget,
            _ => default,
        };
        MonsterWaves = battleIndex switch
        {
            1U => towerLevel.FirstWaves.SelectAsArray(static (w, context) => BattleWave.Create(w, context), context),
            2U => towerLevel.SecondWaves.SelectAsArray(static (w, context) => BattleWave.Create(w, context), context),
            _ => [],
        };
    }

    [ObservableProperty]
    public partial string? Time { get; private set; }

    [ObservableProperty]
    public partial ImmutableArray<AvatarView> Avatars { get; private set; } = [];

    public NameDescription? Gadget { get; }

    public ImmutableArray<BattleWave> MonsterWaves { get; }

    public uint IndexValue { get; }

    public static BattleView Create(TowerLevel level, uint index, SpiralAbyssMetadataContext context)
    {
        return new(level, index, context);
    }

    public void Attach(SpiralAbyssBattle battle, TimeSpan offset, SpiralAbyssMetadataContext context)
    {
        Time = $"{DateTimeOffset.FromUnixTimeSeconds(battle.Timestamp).ToOffset(offset):yyyy.MM.dd HH:mm:ss}";
        Avatars = battle.Avatars.SelectAsArray(static (a, context) => AvatarView.From(context.GetAvatar(a.Id)), context);
    }
}
