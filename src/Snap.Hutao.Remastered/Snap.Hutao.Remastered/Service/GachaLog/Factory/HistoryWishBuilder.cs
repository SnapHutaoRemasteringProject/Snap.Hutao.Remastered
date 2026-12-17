// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Model.Metadata.Abstraction;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.ViewModel.GachaLog;
using Snap.Hutao.Remastered.Web.Hoyolab.Hk4e.Event.GachaInfo;

namespace Snap.Hutao.Remastered.Service.GachaLog.Factory;

public sealed class HistoryWishBuilder
{
    private readonly GachaEvent gachaEvent;

    private readonly Dictionary<IStatisticsItemConvertible, int> orangeUpCounter = [];
    private readonly Dictionary<IStatisticsItemConvertible, int> purpleUpCounter = [];
    private readonly Dictionary<IStatisticsItemConvertible, int> orangeCounter = [];
    private readonly Dictionary<IStatisticsItemConvertible, int> purpleCounter = [];
    private readonly Dictionary<IStatisticsItemConvertible, int> blueCounter = [];

    private int totalCountTracker;

    private HistoryWishBuilder(GachaEvent gachaEvent, GachaLogServiceMetadataContext context)
    {
        this.gachaEvent = gachaEvent;
        ConfigType = gachaEvent.Type;

        switch (ConfigType)
        {
            case GachaType.ActivityAvatar or GachaType.SpecialActivityAvatar:
                orangeUpCounter = CreateUpCounter(gachaEvent.UpOrangeList, id => context.GetAvatar(id));
                purpleUpCounter = CreateUpCounter(gachaEvent.UpPurpleList, id => context.GetAvatar(id));
                break;
            case GachaType.ActivityWeapon:
                orangeUpCounter = CreateUpCounter(gachaEvent.UpOrangeList, id => context.GetWeapon(id));
                purpleUpCounter = CreateUpCounter(gachaEvent.UpPurpleList, id => context.GetWeapon(id));
                break;
            case GachaType.ActivityCity:
                orangeUpCounter = CreateUpCounter(gachaEvent.UpOrangeList, id => id.StringLength is 8U ? (IStatisticsItemConvertible)context.GetAvatar(id) : context.GetWeapon(id));
                purpleUpCounter = CreateUpCounter(gachaEvent.UpPurpleList, id => id.StringLength is 8U ? (IStatisticsItemConvertible)context.GetAvatar(id) : context.GetWeapon(id));
                break;
        }
    }

    public GachaType ConfigType { get; }

    public DateTimeOffset From { get => gachaEvent.From; }

    public DateTimeOffset To { get => gachaEvent.To; }

    public bool IsEmpty { get => totalCountTracker <= 0; }

    public static HistoryWishBuilder Create(GachaEvent gachaEvent, GachaLogServiceMetadataContext context)
    {
        return new(gachaEvent, context);
    }

    public bool IncreaseOrange(IStatisticsItemConvertible item)
    {
        orangeCounter.IncreaseByOne(item);
        ++totalCountTracker;

        return orangeUpCounter.TryIncreaseByOne(item);
    }

    public void IncreasePurple(IStatisticsItemConvertible item)
    {
        purpleUpCounter.TryIncreaseByOne(item);
        purpleCounter.IncreaseByOne(item);
        ++totalCountTracker;
    }

    public void IncreaseBlue(IStatisticsItemConvertible item)
    {
        blueCounter.IncreaseByOne(item);
        ++totalCountTracker;
    }

    public HistoryWish ToHistoryWish()
    {
        HistoryWish historyWish = new()
        {
            // Base
            Name = gachaEvent.Name,
            From = gachaEvent.From,
            To = gachaEvent.To,
            TotalCount = totalCountTracker,

            // Fill
            Version = gachaEvent.Version,
            BannerImage = gachaEvent.Banner,
            OrangeUpList = orangeUpCounter.ToStatisticsImmutableArray(),
            PurpleUpList = purpleUpCounter.ToStatisticsImmutableArray(),
            SummaryList = orangeCounter.ToStatisticsImmutableArray(),
            PurpleList = purpleCounter.ToStatisticsImmutableArray(),
            BlueList = blueCounter.ToStatisticsImmutableArray(),
        };

        return historyWish;
    }

    private static Dictionary<IStatisticsItemConvertible, int> CreateUpCounter(HashSet<uint> ids, Func<uint, IStatisticsItemConvertible> resolve)
    {
        Dictionary<IStatisticsItemConvertible, int> counter = [];
        foreach (uint id in ids)
        {
            counter.TryAdd(resolve(id), 0);
        }

        return counter;
    }
}