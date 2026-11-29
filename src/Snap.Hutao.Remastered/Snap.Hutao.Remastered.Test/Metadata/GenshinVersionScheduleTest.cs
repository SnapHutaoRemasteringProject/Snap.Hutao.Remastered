// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Service.Metadata.Provider.Proto;

namespace Snap.Hutao.Remastered.Test.Metadata;

[TestClass]
public sealed class GenshinVersionScheduleTest
{
    [TestMethod]
    public void UsesKnownVersionStartsAndRejectsThePrecedingInstant()
    {
        Assert.AreEqual(new Version(7, 1), At(2026, 11, 4, 5, 59));
        Assert.AreEqual(new Version(7, 2), At(2026, 11, 4, 6, 0));
        Assert.AreEqual(new Version(7, 2), At(2026, 11, 29, 12, 0));
    }

    [TestMethod]
    public void HandlesTheKnownLongAndShortVersions()
    {
        // 1.1 ran 44 days.
        Assert.AreEqual(new Version(1, 1), At(2020, 12, 23, 5, 59));
        Assert.AreEqual(new Version(1, 2), At(2020, 12, 23, 6, 0));

        // 2.7 was delayed to 2022-05-31, and 2.8 lasted 43 days.
        Assert.AreEqual(new Version(2, 6), At(2022, 5, 31, 5, 59));
        Assert.AreEqual(new Version(2, 7), At(2022, 5, 31, 6, 0));
        Assert.AreEqual(new Version(2, 7), At(2022, 7, 13, 5, 59));
        Assert.AreEqual(new Version(2, 8), At(2022, 7, 13, 6, 0));

        // 3.1–3.3 were five-week versions.
        Assert.AreEqual(new Version(3, 0), At(2022, 9, 28, 5, 59));
        Assert.AreEqual(new Version(3, 1), At(2022, 9, 28, 6, 0));
        Assert.AreEqual(new Version(3, 2), At(2022, 11, 2, 6, 0));
        Assert.AreEqual(new Version(3, 3), At(2022, 12, 7, 6, 0));
        Assert.AreEqual(new Version(3, 4), At(2023, 1, 18, 6, 0));
    }

    [TestMethod]
    public void HandlesTheSixToSevenTransitionAndExtrapolates()
    {
        Assert.AreEqual(new Version(6, 7), At(2026, 8, 12, 5, 59));
        Assert.AreEqual(new Version(7, 0), At(2026, 8, 12, 6, 0));

        Assert.AreEqual(new Version(7, 3), At(2026, 12, 16, 6, 0));
        Assert.AreEqual(new Version(7, 4), At(2027, 1, 27, 6, 0));
    }

    private static Version At(int year, int month, int day, int hour, int minute)
    {
        return GenshinVersionSchedule.GetCurrentVersion(
            new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(8)));
    }
}
