namespace Penzy.Api;

// Request and response bodies, named after the schemas in openapi.yaml. Serialized in
// camelCase. Money fields only appear in responses to their owner: never in
// CircleMember, CircleProfile or FeedItem.

public sealed record MeResponse(Guid Id, string DisplayName, string TimeZone, int ActiveLevel);
public sealed record UpdateMeRequest(string? DisplayName, string? TimeZone);

public sealed record SharingBody(bool? ShareUrges, bool? ShareGoalFirst, bool? ShareCheckins);

public sealed record LevelResponse(
    int Level, string Name, string Status, int CompletionPoints,
    long? TargetCents, long? ProgressCents, bool MoneyDone, DateTime? CompletedAt, string Payout);

public sealed record UpdateLevelRequest(long? TargetCents, long? ProgressCents, bool? MoneyDone);

/// <param name="ProgressCents">What's still saved for the level, below its target; 0 when omitted.</param>
public sealed record ReopenRequest(long? ProgressCents);

public sealed record ReopenedResponse(IReadOnlyList<LevelResponse> Levels, int PointsLost, int TotalPoints);

public sealed record TodayResponse(DateOnly Day, bool CheckedIn, bool? CleanDay, string? GoalFirst, int WaitingUrges, int PointsToday);

public sealed record AwardResponse(bool Awarded, int BasePoints, double Multiplier, int Points, int TotalPoints);

public sealed record CleanDayRequest(bool? Clean);
public sealed record GoalFirstRequest(string? Action);

public sealed record ParseUrgeRequest(string? Transcript);
public sealed record ParseUrgeResponse(string Item, long? PriceCents);

public sealed record CreateUrgeRequest(string? Item, long? PriceCents, string? Transcript);
public sealed record UrgeDecisionRequest(string? Decision);

public sealed record UrgeResponse(
    Guid Id, string Item, long? PriceCents, string Status, DateTime LoggedAt, DateTime DecideAfter,
    DateTime? DecidedAt, int? GoalDelayDays);

public sealed record PointsResponse(int Total, int ThisMonth, int StreakDays, double Multiplier, int FreezesLeftThisMonth);

public sealed record CircleMemberResponse(
    Guid UserId, string DisplayName, int Rank, int Points, int Level, int StreakDays, bool IsMe);

public sealed record Connection(Guid UserId, string DisplayName);

public sealed record CircleProfileResponse(
    Guid UserId, string DisplayName, int Rank, int Points, int Level, int StreakDays, bool IsMe,
    string LevelName, IReadOnlyList<Connection> SharedConnections, int HiddenConnections);

public sealed record FeedItemResponse(Guid UserId, string DisplayName, string Kind, int Points, DateTime At);

public sealed record InviteResponse(string Code, DateTime ExpiresAt);
public sealed record RedeemRequest(bool? ShareBack);
