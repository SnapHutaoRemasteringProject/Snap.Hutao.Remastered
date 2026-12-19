// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Entity;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Preset;

[Service(ServiceLifetime.Singleton, typeof(ILaunchGamePresetService))]
public sealed partial class LaunchGamePresetService : ILaunchGamePresetService
{
    private readonly ILaunchGamePresetRepository launchGamePresetRepository;

    [GeneratedConstructor]
    public partial LaunchGamePresetService(IServiceProvider serviceProvider);

    public LaunchGamePresetConfig? GetActivePresetConfig()
    {
        return launchGamePresetRepository.GetActivePresetConfig();
    }

    public ImmutableArray<LaunchGamePresetConfig> GetAllPresetConfigs()
    {
        return launchGamePresetRepository.GetAllPresetConfigs();
    }

    public LaunchGamePresetConfig SavePresetConfig(LaunchGamePresetConfig config)
    {
        if (config.InnerId == Guid.Empty)
        {
            config.InnerId = Guid.NewGuid();
        }

        config.IsActive = true;
        launchGamePresetRepository.SavePresetConfig(config);
        return config;
    }

    public void DeletePresetConfig(Guid configId)
    {
        launchGamePresetRepository.DeletePresetConfigById(configId);
    }
}
