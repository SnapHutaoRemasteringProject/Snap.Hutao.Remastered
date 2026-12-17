// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Database;
using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Model.Metadata.Abstraction;
using Snap.Hutao.Remastered.Service.GachaLog.QueryProvider;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.Web.Hoyolab.Hk4e.Event.GachaInfo;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.GachaLog;

public sealed class GachaLogFetchContext
{
    private readonly GachaLogServiceMetadataContext serviceContext;
    private readonly IGachaLogRepository repository;
    private readonly bool isLazy;

    public GachaLogFetchContext(IGachaLogRepository repository, GachaLogServiceMetadataContext serviceContext, bool isLazy)
    {
        this.repository = repository;
        this.serviceContext = serviceContext;
        this.isLazy = isLazy;
    }

    public GachaLogFetchStatus Status { get; set; } = default!;

    public List<GachaItem> ItemsToAdd { get; set; } = [];

    public GachaArchive? TargetArchive { get; set; }

    public long? DbEndId { get; set; }

    public GachaLogTypedQueryOptions TypedQueryOptions { get; set; } = default!;

    public bool CurrentTypeAddingCompleted { get; set; }

    public GachaType CurrentType { get; set; }

    /// <summary>
    /// Names of fetched items that could not be saved, across all query types: the local metadata
    /// does not know the name and the game sent no item id to keep instead.
    /// </summary>
    public HashSet<string> MissingMetadataNames { get; } = [];

    /// <summary>
    /// Id of the oldest record of the current query type that could not be saved.
    /// That record and everything newer are left out of this save, so the stored history stays
    /// gap free and the next refresh fetches them again once the metadata has caught up.
    /// </summary>
    public long? MissingMetadataCutoffId { get; set; }

    public void ResetType(GachaType configType, in GachaLogQuery query)
    {
        DbEndId = null;
        CurrentType = configType;
        ItemsToAdd.Clear();
        MissingMetadataCutoffId = null;
        Status = new(configType);
        TypedQueryOptions = new(query, configType);
        CurrentTypeAddingCompleted = false;
    }

    public void ResetCurrentPage()
    {
        Status = new(CurrentType);
    }

    public void EnsureArchiveAndEndId(GachaLogItem item, IAdvancedDbCollectionView<GachaArchive> archives, IGachaLogRepository repository)
    {
        TargetArchive ??= GachaArchiveOperation.GetOrAdd(repository, item.Uid, archives);
        DbEndId ??= repository.GetNewestGachaItemIdByArchiveIdAndQueryType(TargetArchive.InnerId, CurrentType);
    }

    public bool ShouldAddItem(GachaLogItem item)
    {
        // For non-lazy mode, all items should be added
        return !isLazy || item.Id > DbEndId; // DbEndId will be evaluated to 0 if null
    }

    public bool HasReachCurrentTypeEnd(ImmutableArray<GachaLogItem> items)
    {
        return CurrentTypeAddingCompleted || items.Length < GachaLogTypedQueryOptions.Size;
    }

    public void AddItem(GachaLogItem item)
    {
        ArgumentNullException.ThrowIfNull(TargetArchive);

        // Keep paging even when the item is unknown, so older items of this type are still saved.
        TypedQueryOptions.EndId = item.Id;

        if (serviceContext.TryGetItemByNameAndType(item.Name, item.ItemType, out Model.Item? metadataItem))
        {
            ItemsToAdd.Add(GachaItem.From(TargetArchive.InnerId, item, metadataItem.Id));
            Status.Items.Add(metadataItem);
            return;
        }

        // An item newer than the local metadata keeps the id the game sent; statistics show it
        // as an unknown item until the metadata catches up.
        if (uint.TryParse(item.ItemId, out uint itemId) && itemId.StringLength is 5U or 8U)
        {
            ItemsToAdd.Add(GachaItem.From(TargetArchive.InnerId, item, itemId));
            Status.Items.Add(itemId.StringLength is 8U ? serviceContext.GetAvatar(itemId).GetOrCreateItem() : serviceContext.GetWeapon(itemId).GetOrCreateItem());
            return;
        }

        MissingMetadataNames.Add(item.Name);

        // Pages run from newest to oldest, so the last unsaved record seen is the oldest one.
        MissingMetadataCutoffId = item.Id;
    }

    public void SaveItems()
    {
        if (MissingMetadataCutoffId is { } cutoffId)
        {
            ItemsToAdd.RemoveAll(item => item.Id >= cutoffId);
        }

        if (ItemsToAdd.Count <= 0)
        {
            return;
        }

        if (TargetArchive is null)
        {
            return;
        }

        if (!isLazy && MissingMetadataCutoffId is { } beforeId)
        {
            // Aggressive mode with held back records: replace only the range saved this time, in one
            // transaction, and keep any stored records from the cutoff onwards.
            repository.ReplaceGachaItemRangeByArchiveIdAndQueryTypeInRange(TargetArchive.InnerId, TypedQueryOptions.Type, TypedQueryOptions.EndId, beforeId, ItemsToAdd);
            return;
        }

        if (!isLazy)
        {
            // Aggressive mode: Remove all items of the same type and newer than end id
            repository.RemoveGachaItemRangeByArchiveIdAndQueryTypeNewerThanEndId(TargetArchive.InnerId, TypedQueryOptions.Type, TypedQueryOptions.EndId);
        }

        repository.AddGachaItemRange(ItemsToAdd);
    }

    public void CompleteCurrentTypeAdding()
    {
        CurrentTypeAddingCompleted = true;
    }

    public void Report(IProgress<GachaLogFetchStatus> progress, bool isAuthKeyTimeout = false)
    {
        Status.AuthKeyTimeout = isAuthKeyTimeout;
        progress.Report(Status);
    }
}