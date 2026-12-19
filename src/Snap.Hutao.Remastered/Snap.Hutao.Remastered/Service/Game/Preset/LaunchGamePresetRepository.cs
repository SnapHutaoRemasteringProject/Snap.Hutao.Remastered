// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Database;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Model.Entity.Database;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Preset;

[Service(ServiceLifetime.Singleton, typeof(ILaunchGamePresetRepository))]
public sealed partial class LaunchGamePresetRepository : ILaunchGamePresetRepository
{
    [GeneratedConstructor]
    public partial LaunchGamePresetRepository(IServiceProvider serviceProvider);

    public partial IServiceProvider ServiceProvider { get; }

    public LaunchGamePresetConfig? GetActivePresetConfig()
    {
        using IServiceScope scope = ServiceProvider.CreateScope();
        AppDbContext appDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return AppDbQueries.ActiveLaunchGamePresetConfig(appDbContext);
    }

    public ImmutableArray<LaunchGamePresetConfig> GetAllPresetConfigs()
    {
        using IServiceScope scope = ServiceProvider.CreateScope();
        AppDbContext appDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return [.. AppDbQueries.OrderedLaunchGamePresetConfigs(appDbContext)];
    }

    public void SavePresetConfig(LaunchGamePresetConfig config)
    {
        using SentrySpanScope span = SentrySpanScope.StartChild("db.save_launch_preset", config.Name);

        using IServiceScope scope = ServiceProvider.CreateScope();
        AppDbContext appDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        LaunchGamePresetConfig[] others = AppDbQueries.OtherActiveLaunchGamePresetConfigs(appDbContext, config.InnerId);
        foreach (LaunchGamePresetConfig other in others)
        {
            appDbContext.Attach(other);
            other.IsActive = false;
        }

        LaunchGamePresetConfig? existing = AppDbQueries.LaunchGamePresetConfigById(appDbContext, config.InnerId);
        if (existing is not null)
        {
            appDbContext.Attach(existing);
            existing.Name = config.Name;
            existing.IsActive = config.IsActive;
            existing.SettingsJson = config.SettingsJson;
        }
        else
        {
            appDbContext.LaunchGamePresetConfigs.Add(config);
        }

        appDbContext.SaveChanges();
    }

    public void DeletePresetConfigById(Guid configId)
    {
        using SentrySpanScope span = SentrySpanScope.StartChild("db.delete_launch_preset", $"{configId}");
        using IServiceScope scope = ServiceProvider.CreateScope();
        AppDbContext appDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        AppDbQueries.DeleteByInnerId<LaunchGamePresetConfig>(appDbContext, configId);
    }
}
