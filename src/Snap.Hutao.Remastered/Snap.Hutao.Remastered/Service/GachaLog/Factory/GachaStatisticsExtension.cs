// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.Model.Metadata.Abstraction;
using Snap.Hutao.Remastered.ViewModel.GachaLog;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Windows.UI;

namespace Snap.Hutao.Remastered.Service.GachaLog.Factory;

public static class GachaStatisticsExtension
{
    private static readonly ConcurrentDictionary<string, Color> KnownColors = [];

    extension(List<SummaryItem> summaryItems)
    {
        public void CompleteAdding(int guaranteeOrangeThreshold)
        {
            // We can't trust first item's prev state.
            bool isPreviousUp = true;

            // Mark the IsGuarantee
            foreach (SummaryItem item in summaryItems)
            {
                // An item newer than the local metadata has no known rarity, so it must not decide whether
                // the next featured 5-star was a guarantee.
                if (item.Quality is not QualityType.QUALITY_NONE)
                {
                    if (item.IsUp && !isPreviousUp)
                    {
                        item.IsGuarantee = true;
                    }

                    isPreviousUp = item.IsUp;
                }

                item.Color = GetUniqueColorByName(item.Name);
                item.GuaranteeOrangeThreshold = guaranteeOrangeThreshold;
            }

            // Reverse items
            summaryItems.Reverse();
        }
    }

    extension<TItem>(Dictionary<TItem, int> countDict)
        where TItem : IStatisticsItemConvertible
    {
        public ImmutableArray<StatisticsItem> ToStatisticsImmutableArray()
        {
            return [.. countDict.Select(kvp => kvp.Key.ToStatisticsItem(kvp.Value)).OrderByDescending(item => item.Count)];
        }
    }

    [SuppressMessage("", "IDE0057")]
    private static Color GetUniqueColorByName(string name)
    {
        if (KnownColors.TryGetValue(name, out Color color))
        {
            return color;
        }

        ReadOnlySpan<byte> codes = MD5.HashData(Encoding.UTF8.GetBytes(name));

        // ReSharper disable once ReplaceSliceWithRangeIndexer
        Color current = Color.FromArgb(255, codes.Slice(0, 5).Average(), codes.Slice(5, 5).Average(), codes.Slice(10, 5).Average());
        KnownColors.TryAdd(name, current);
        return current;
    }
}