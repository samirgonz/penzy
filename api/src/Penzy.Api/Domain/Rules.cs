namespace Penzy.Api.Domain;

/// <summary>Points for actions, never amounts (see the README).</summary>
public static class PointRules
{
    public const int Checkin = 10;
    public const int CleanDay = 10;
    public const int UrgeSkipped = 25;
    public const int GoalFirst = 50;

    /// <summary>Streak multiplier on daily points: 1.5x from 7 days, 2x from 30 (the maximum).</summary>
    public static decimal Multiplier(int streakDays) =>
        streakDays >= 30 ? 2.00m : streakDays >= 7 ? 1.50m : 1.00m;

    public static int Apply(int basePoints, decimal multiplier) =>
        (int)Math.Round(basePoints * multiplier, MidpointRounding.AwayFromZero);
}

public static class LevelRules
{
    /// <summary>A level's money is done once the saved amount reaches a (positive) target.</summary>
    public static bool ReachedTarget(long? targetCents, long? progressCents) =>
        targetCents is > 0 && progressCents is { } p && p >= targetCents;

    /// <summary>
    /// The target a level has until the user sets one: $1,000 for level 1, the starter
    /// emergency fund. The others depend on the person (their debt, their expenses).
    /// </summary>
    public static long? DefaultTargetCents(int level) => level == 1 ? 100_000 : null;
}

/// <param name="Days">Days in a row with a check-in.</param>
/// <param name="FreezesToUse">
/// Missed days the monthly freeze covers but that aren't recorded yet; the next
/// check-in records them.
/// </param>
public sealed record Streak(int Days, IReadOnlyList<DateOnly> FreezesToUse);

public static class StreakRules
{
    /// <summary>How far back a streak is followed; past this it's capped.</summary>
    public const int LookbackDays = 400;

    /// <summary>
    /// A day counts when the user checked in. Today counts once checked in; until then
    /// the streak runs to yesterday. A missed day ends the streak, unless it's a single
    /// missed day (the day before it counts) and the free freeze for that calendar
    /// month is unused. A frozen day keeps the streak going but doesn't add to it.
    /// </summary>
    public static Streak Compute(DateOnly today, IReadOnlyDictionary<DateOnly, DayLog> logs)
    {
        bool Counted(DateOnly d) => logs.TryGetValue(d, out var log) && log.CheckedIn;
        bool Frozen(DateOnly d) => logs.TryGetValue(d, out var log) && log.FreezeUsed;

        var monthsWithFreeze = logs.Values
            .Where(l => l.FreezeUsed)
            .Select(l => (l.Day.Year, l.Day.Month))
            .ToHashSet();

        var freezes = new List<DateOnly>();
        var days = 0;
        var day = Counted(today) ? today : today.AddDays(-1);

        for (var i = 0; i < LookbackDays; i++, day = day.AddDays(-1))
        {
            if (Counted(day)) { days++; continue; }
            if (Frozen(day)) continue;
            if (Counted(day.AddDays(-1)) && monthsWithFreeze.Add((day.Year, day.Month)))
            {
                freezes.Add(day);
                continue;
            }
            break;
        }

        return new Streak(days, freezes);
    }

    /// <summary>0 or 1: whether this month's freeze is still free, counting one about to be used.</summary>
    public static int FreezesLeft(DateOnly today, IReadOnlyDictionary<DateOnly, DayLog> logs, Streak streak)
    {
        var used = logs.Values.Any(l => l.FreezeUsed && l.Day.Year == today.Year && l.Day.Month == today.Month)
                   || streak.FreezesToUse.Any(d => d.Year == today.Year && d.Month == today.Month);
        return used ? 0 : 1;
    }
}

public static class UserClock
{
    public const string DefaultTimeZone = "America/Vancouver";

    public static TimeZoneInfo Zone(string timeZoneId) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) ? zone : TimeZoneInfo.Utc;

    public static bool IsValidZone(string timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _);

    public static DateOnly Today(DateTimeOffset utcNow, string timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, Zone(timeZoneId)).DateTime);

    /// <summary>The UTC instants a local day starts and ends at.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) DayBoundsUtc(DateOnly day, string timeZoneId)
    {
        var zone = Zone(timeZoneId);
        return (ToUtc(day, zone), ToUtc(day.AddDays(1), zone));
    }

    private static DateTime ToUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // Midnight can fall in a DST gap in a few zones; step forward until it's valid.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
