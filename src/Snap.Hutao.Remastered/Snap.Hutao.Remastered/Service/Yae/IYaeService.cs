// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Google.Protobuf;
using Snap.Hutao.Remastered.Model.InterChange.Achievement;
using Snap.Hutao.Remastered.Model.InterChange.Inventory;
using Snap.Hutao.Remastered.Service.Yae.PlayerStore;
using Snap.Hutao.Remastered.ViewModel.Game;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Yae;

public interface IYaeService
{
    ValueTask<UIAF?> GetAchievementAsync(IViewModelSupportLaunchExecution viewModel);

    ValueTask<UIIF?> GetInventoryAsync(IViewModelSupportLaunchExecution viewModel);

    ValueTask<ByteString?> GetPlayerStoreBytesAsync(IViewModelSupportLaunchExecution viewModel);

    ValueTask<PlayerStoreResult?> GetPlayerStoreResultAsync(IViewModelSupportLaunchExecution viewModel);

    ValueTask<ImmutableArray<uint>?> GetCompletedParentQuestIdsAsync(IViewModelSupportLaunchExecution viewModel);
}