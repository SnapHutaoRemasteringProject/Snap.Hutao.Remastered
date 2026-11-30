// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Metadata.Provider.Proto;

/// <summary>
/// Resolves the Genshin Impact version that is current for a local timestamp.
/// </summary>
/// <remarks>
/// A proto bundle is normally published for the version that is about to run, so the provider only
/// takes the fast path when the cached bundle belongs to the version computed here. Most versions
/// last 42 days, but several did not: 1.1 lasted 44 days, 2.7 lasted 62, 2.8 lasted 43, and 3.1–3.3
/// lasted 35 days each. Those exceptions are recorded as explicit start instants instead of being
/// derived from the previous version. Only versions after the last known entry use the 42-day
/// cadence, so a future exception (including a skipped or added minor version) must be added here.
/// </remarks>
internal static class GenshinVersionSchedule
{
    private static readonly TimeSpan NormalDuration = TimeSpan.FromDays(42);

    private static readonly VersionEntry[] KnownStarts =
    [
        new(1, 0, At(2020, 9, 28)),
        new(1, 1, At(2020, 11, 11)),
        new(1, 2, At(2020, 12, 23)),
        new(1, 3, At(2021, 2, 3)),
        new(1, 4, At(2021, 3, 17)),
        new(1, 5, At(2021, 4, 28)),
        new(1, 6, At(2021, 6, 9)),
        new(2, 0, At(2021, 7, 21)),
        new(2, 1, At(2021, 9, 1)),
        new(2, 2, At(2021, 10, 13)),
        new(2, 3, At(2021, 11, 24)),
        new(2, 4, At(2022, 1, 5)),
        new(2, 5, At(2022, 2, 16)),
        new(2, 6, At(2022, 3, 30)),

        // 2.7 was delayed to 2022-05-31 (62 days after 2.6).
        new(2, 7, At(2022, 5, 31)),
        new(2, 8, At(2022, 7, 13)),
        new(3, 0, At(2022, 8, 24)),

        // 3.1–3.3 were five-week versions; 3.4 returned to the 42-day cadence.
        new(3, 1, At(2022, 9, 28)),
        new(3, 2, At(2022, 11, 2)),
        new(3, 3, At(2022, 12, 7)),
        new(3, 4, At(2023, 1, 18)),
        new(3, 5, At(2023, 3, 1)),
        new(3, 6, At(2023, 4, 12)),
        new(3, 7, At(2023, 5, 24)),
        new(3, 8, At(2023, 7, 5)),
        new(4, 0, At(2023, 8, 16)),
        new(4, 1, At(2023, 9, 27)),
        new(4, 2, At(2023, 11, 8)),
        new(4, 3, At(2023, 12, 20)),
        new(4, 4, At(2024, 1, 31)),
        new(4, 5, At(2024, 3, 13)),
        new(4, 6, At(2024, 4, 24)),
        new(4, 7, At(2024, 6, 5)),
        new(4, 8, At(2024, 7, 17)),
        new(5, 0, At(2024, 8, 28)),
        new(5, 1, At(2024, 10, 9)),
        new(5, 2, At(2024, 11, 20)),
        new(5, 3, At(2025, 1, 1)),
        new(5, 4, At(2025, 2, 12)),
        new(5, 5, At(2025, 3, 26)),
        new(5, 6, At(2025, 5, 7)),
        new(5, 7, At(2025, 6, 18)),
        new(5, 8, At(2025, 7, 30)),
        new(6, 0, At(2025, 9, 10)),
        new(6, 1, At(2025, 10, 22)),
        new(6, 2, At(2025, 12, 3)),
        new(6, 3, At(2026, 1, 14)),
        new(6, 4, At(2026, 2, 25)),
        new(6, 5, At(2026, 4, 8)),
        new(6, 6, At(2026, 5, 20)),
        new(6, 7, At(2026, 7, 1)),

        // 6.x ended at 6.7; 7.0 started 42 days after 6.7.
        new(7, 0, At(2026, 8, 12)),
        new(7, 1, At(2026, 9, 23)),
        new(7, 2, At(2026, 11, 4)),
    ];

    /// <summary>
    /// Returns the version that a local timestamp belongs to. Versions released after the last
    /// known entry are extrapolated with the normal 42-day duration.
    /// </summary>
    public static Version GetCurrentVersion(DateTimeOffset now)
    {
        VersionEntry current = KnownStarts[0];
        foreach (VersionEntry entry in KnownStarts)
        {
            if (entry.Start > now)
            {
                break;
            }

            current = entry;
        }

        DateTimeOffset start = current.Start;
        int major = current.Major;
        int minor = current.Minor;

        // The table already encodes the exceptional durations between known versions. Extrapolate
        // only beyond the last known start; extrapolating from an earlier entry would misdate a
        // delayed version (for example 2.6 → 2.7).
        if (now < KnownStarts[^1].Start)
        {
            return new Version(major, minor);
        }

        while (start + NormalDuration <= now)
        {
            start += NormalDuration;
            (major, minor) = Next(major, minor);
        }

        return new Version(major, minor);
    }

    private static (int Major, int Minor) Next(int major, int minor)
    {
        // Genshin uses X.0–X.8 (with the known exception that 6.x ended at 6.7).
        return minor >= 8 ? (major + 1, 0) : (major, minor + 1);
    }

    private static DateTimeOffset At(int year, int month, int day)
    {
        // Version maintenance completes at 06:00 in the CN server time zone (UTC+8).
        return new DateTimeOffset(year, month, day, 6, 0, 0, TimeSpan.FromHours(8));
    }

    private readonly record struct VersionEntry(int Major, int Minor, DateTimeOffset Start);
}
