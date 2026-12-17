using Penzy.Api.Domain;

namespace Penzy.Api.Tests;

public class RulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 17);

    private static Dictionary<DateOnly, DayLog> CheckedIn(params int[] daysAgo) =>
        daysAgo.Select(n => Today.AddDays(-n)).ToDictionary(d => d, d => DayLog.Empty(d) with { CheckedIn = true });

    [Theory]
    [InlineData(0, 1.00)]
    [InlineData(6, 1.00)]
    [InlineData(7, 1.50)]
    [InlineData(29, 1.50)]
    [InlineData(30, 2.00)]
    [InlineData(365, 2.00)]
    public void Multiplier_steps_up_at_7_and_30_days(int streak, double expected) =>
        Assert.Equal((decimal)expected, PointRules.Multiplier(streak));

    [Theory]
    [InlineData(10, 1.0, 10)]
    [InlineData(10, 1.5, 15)]
    [InlineData(25, 1.5, 38)] // 37.5 rounds away from zero
    [InlineData(50, 2.0, 100)]
    public void Points_round_half_away_from_zero(int basePoints, double multiplier, int expected) =>
        Assert.Equal(expected, PointRules.Apply(basePoints, (decimal)multiplier));

    [Fact]
    public void No_check_ins_is_no_streak() =>
        Assert.Equal(0, StreakRules.Compute(Today, new Dictionary<DateOnly, DayLog>()).Days);

    [Fact]
    public void Streak_counts_today_once_checked_in() =>
        Assert.Equal(3, StreakRules.Compute(Today, CheckedIn(0, 1, 2)).Days);

    [Fact]
    public void Streak_runs_to_yesterday_until_today_is_checked_in() =>
        Assert.Equal(2, StreakRules.Compute(Today, CheckedIn(1, 2)).Days);

    [Fact]
    public void A_single_missed_day_uses_the_monthly_freeze()
    {
        var streak = StreakRules.Compute(Today, CheckedIn(0, 1, 3, 4));
        Assert.Equal(4, streak.Days);
        Assert.Equal([Today.AddDays(-2)], streak.FreezesToUse);
    }

    [Fact]
    public void Two_missed_days_in_a_row_end_the_streak()
    {
        var streak = StreakRules.Compute(Today, CheckedIn(0, 1, 4, 5));
        Assert.Equal(2, streak.Days);
        Assert.Empty(streak.FreezesToUse);
    }

    [Fact]
    public void Only_one_freeze_per_calendar_month()
    {
        // Dec 15 and Dec 12 are both single missed days; only the first (latest) is covered.
        var streak = StreakRules.Compute(Today, CheckedIn(0, 1, 3, 4, 6, 7));
        Assert.Equal(4, streak.Days);
        Assert.Equal([Today.AddDays(-2)], streak.FreezesToUse);
    }

    [Fact]
    public void A_recorded_freeze_keeps_the_streak_and_uses_up_the_month()
    {
        var logs = CheckedIn(0, 1, 3, 4, 6, 7);
        logs[Today.AddDays(-2)] = DayLog.Empty(Today.AddDays(-2)) with { FreezeUsed = true };
        var streak = StreakRules.Compute(Today, logs);
        Assert.Equal(4, streak.Days); // the second gap (Dec 12) has no freeze left
        Assert.Empty(streak.FreezesToUse);
        Assert.Equal(0, StreakRules.FreezesLeft(Today, logs, streak));
    }

    [Fact]
    public void Each_month_has_its_own_freeze()
    {
        // Missed Dec 2 and Nov 29: different months, so both are covered.
        var today = new DateOnly(2026, 12, 4);
        var logs = new[] { 0, 1, 3, 4, 6, 7 }.Select(n => today.AddDays(-n))
            .ToDictionary(d => d, d => DayLog.Empty(d) with { CheckedIn = true });
        var streak = StreakRules.Compute(today, logs);
        Assert.Equal(6, streak.Days);
        Assert.Equal([new DateOnly(2026, 12, 2), new DateOnly(2026, 11, 29)], streak.FreezesToUse);
    }

    [Fact]
    public void Freezes_left_is_1_until_used() =>
        Assert.Equal(1, StreakRules.FreezesLeft(Today, CheckedIn(0), StreakRules.Compute(Today, CheckedIn(0))));

    [Fact]
    public void Today_follows_the_users_time_zone()
    {
        var utc = new DateTimeOffset(2026, 12, 17, 6, 0, 0, TimeSpan.Zero); // 22:00 on the 16th in Vancouver
        Assert.Equal(new DateOnly(2026, 12, 16), UserClock.Today(utc, "America/Vancouver"));
        Assert.Equal(new DateOnly(2026, 12, 17), UserClock.Today(utc, "Europe/London"));
    }

    [Fact]
    public void Day_bounds_are_local_midnights()
    {
        // Regina is UTC-6 all year. Zones whose rules change (Vancouver) give different
        // answers on machines with older or newer time zone data.
        var (start, end) = UserClock.DayBoundsUtc(new DateOnly(2026, 12, 17), "America/Regina");
        Assert.Equal(new DateTime(2026, 12, 17, 6, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 12, 18, 6, 0, 0, DateTimeKind.Utc), end);
    }

    [Fact]
    public void Unknown_time_zones_are_rejected()
    {
        Assert.True(UserClock.IsValidZone("America/Toronto"));
        Assert.False(UserClock.IsValidZone("Mars/Olympus_Mons"));
        Assert.False(UserClock.IsValidZone(""));
    }

    [Fact]
    public void Invite_codes_are_10_unambiguous_characters()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => InviteCodes.New()).ToList();
        Assert.All(codes, c => Assert.Matches("^[A-HJ-NP-Z2-9]{10}$", c));
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }
}
