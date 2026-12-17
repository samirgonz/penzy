namespace Penzy.Api.Domain;

// Rows as the API works with them. Times are UTC; days (DateOnly) are in the
// user's own time zone.

public sealed record User(Guid Id, string ExternalId, string DisplayName, string TimeZone);

public sealed record DayLog(DateOnly Day, bool CheckedIn, bool? CleanDay, string? GoalFirst, bool FreezeUsed)
{
    public static DayLog Empty(DateOnly day) => new(day, false, null, null, false);
}

public sealed record UserLevel(
    int Level,
    string Name,
    string Status,
    int CompletionPoints,
    long? TargetCents,
    long? ProgressCents,
    bool MoneyDone,
    DateOnly? StartedOn,
    DateTime? CompletedAt,
    string Payout);

public sealed record Urge(
    Guid Id,
    string Item,
    long? PriceCents,
    string? Transcript,
    string Status,
    DateTime LoggedAt,
    DateTime DecideAfter,
    DateTime? DecidedAt);

public sealed record PointEvent(
    long Id,
    Guid UserId,
    DateOnly Day,
    string Kind,
    int BasePoints,
    decimal Multiplier,
    int Points,
    Guid? RefId,
    DateTime CreatedAt);

public sealed record Sharing(bool ShareUrges, bool ShareGoalFirst, bool ShareCheckins)
{
    // Matches the column defaults in db/schema.sql.
    public static readonly Sharing Default = new(true, true, false);
}

public sealed record FeedEntry(Guid UserId, string DisplayName, string Kind, int Points, DateTime At);

public sealed record Invite(string Code, Guid OwnerId, DateTime CreatedAt, DateTime ExpiresAt, int MaxUses, int Uses);

public static class Kinds
{
    public const string Checkin = "checkin";
    public const string CleanDay = "clean_day";
    public const string UrgeSkipped = "urge_skipped";
    public const string GoalFirst = "goal_first";
    public const string LevelComplete = "level_complete";

    /// <summary>Negative: a done level's money target is no longer met, so its completion points come off. Never shown in the feed.</summary>
    public const string LevelReopened = "level_reopened";
}

/// <summary>
/// A level is done while its money target is met, whatever order that happens in. The
/// lowest level that isn't done is active; the others not done are upcoming.
/// </summary>
public static class LevelStatus
{
    public const string Upcoming = "upcoming";
    public const string Active = "active";
    public const string Done = "done";
}

/// <summary>
/// Where a level's completion points stand. They pay out once: after a clawback,
/// completing the level again doesn't pay them a second time.
/// </summary>
public static class Payout
{
    public const string None = "none";
    public const string Paid = "paid";
    public const string ClawedBack = "clawed";
}

public static class UrgeStatus
{
    public const string Waiting = "waiting";
    public const string Skipped = "skipped";
    public const string Bought = "bought";
    public const string Cancelled = "cancelled";

    public static readonly string[] All = [Waiting, Skipped, Bought, Cancelled];
}
