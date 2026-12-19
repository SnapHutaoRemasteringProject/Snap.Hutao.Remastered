// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Entity;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Preset;

public interface ILaunchGamePresetService
{
    LaunchGamePresetConfig? GetActivePresetConfig();

    ImmutableArray<LaunchGamePresetConfig> GetAllPresetConfigs();

    LaunchGamePresetConfig SavePresetConfig(LaunchGamePresetConfig config);

    void DeletePresetConfig(Guid configId);
}
