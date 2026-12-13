// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Windows.UI;

namespace Snap.Hutao.Remastered.Web.Hoyolab.Hk4e.Common.Announcement;

internal static class AnnouncementProgress
{
    internal static double GetRemainingFraction(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        if (start == default || end <= start || now < start || now >= end)
        {
            return 0;
        }

        return (end - now) / (end - start);
    }

    internal static Color GetRemainingColor(TimeSpan remaining)
    {
        return remaining.TotalDays switch
        {
            > 7 => Color.FromArgb(255, 71, 189, 243),
            >= 3 => Color.FromArgb(255, 243, 161, 59),
            _ => Color.FromArgb(255, 241, 92, 99),
        };
    }
}
