using Penzy.Api.Data;
using Penzy.Api.Domain;
using Penzy.Api.Errors;

namespace Penzy.Api;

/// <summary>The signed-in person, taken from the access token (never from the request).</summary>
public sealed record Caller(string ExternalId, string DisplayName);

/// <summary>Every rule of the Penzy API: points, streaks, urges, levels and the circle.</summary>
public sealed class PenzyService(IPenzyStore store, TimeProvider clock)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    // Whole seconds, as the database stores them (DATETIME2(0)), so every response agrees.
    private DateTime NowUtc => new(Now.UtcDateTime.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    // ---- me -----------------------------------------------------------------------------

    public async Task<User> GetOrCreateUserAsync(Caller caller)
    {
        var user = await store.FindUserByExternalIdAsync(caller.ExternalId);
        if (user is not null) return user;

        var name = Truncate(string.IsNullOrWhiteSpace(caller.DisplayName) ? "New user" : caller.DisplayName.Trim(), 80);
        var timeZone = UserClock.DefaultTimeZone;
        return await store.CreateUserAsync(caller.ExternalId, name, timeZone, UserClock.Today(Now, timeZone));
    }

    public async Task<MeResponse> GetMeAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        return await ToMeAsync(user);
    }

    public async Task<MeResponse> UpdateMeAsync(Caller caller, UpdateMeRequest request)
    {
        var user = await GetOrCreateUserAsync(caller);

        if (request.DisplayName is not null)
        {
            var name = request.DisplayName.Trim();
            if (name.Length is 0 or > 80) throw ApiException.BadRequest("displayName must be 1 to 80 characters.");
            user = user with { DisplayName = name };
        }

        if (request.TimeZone is not null)
        {
            if (!UserClock.IsValidZone(request.TimeZone)) throw ApiException.BadRequest("timeZone must be an IANA time zone, e.g. America/Vancouver.");
            user = user with { TimeZone = request.TimeZone };
        }

        await store.UpdateUserAsync(user);
        return await ToMeAsync(user);
    }

    private async Task<MeResponse> ToMeAsync(User user)
    {
        var levels = await store.GetCurrentLevelsAsync([user.Id]);
        return new MeResponse(user.Id, user.DisplayName, user.TimeZone, levels.GetValueOrDefault(user.Id, 1));
    }

    public async Task<SharingBody> GetSharingAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        return ToBody(await store.GetSharingAsync(user.Id));
    }

    public async Task<SharingBody> PutSharingAsync(Caller caller, SharingBody body)
    {
        var user = await GetOrCreateUserAsync(caller);
        var current = await store.GetSharingAsync(user.Id);
        var updated = new Sharing(
            body.ShareUrges ?? current.ShareUrges,
            body.ShareGoalFirst ?? current.ShareGoalFirst,
            body.ShareCheckins ?? current.ShareCheckins);
        await store.SaveSharingAsync(user.Id, updated);
        return ToBody(updated);
    }

    private static SharingBody ToBody(Sharing s) => new(s.ShareUrges, s.ShareGoalFirst, s.ShareCheckins);

    // ---- roadmap ------------------------------------------------------------------------

    public async Task<IReadOnlyList<LevelResponse>> GetRoadmapAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        return (await store.GetLevelsAsync(user.Id)).Select(ToResponse).ToList();
    }

    /// <summary>
    /// Any level can be updated, in any order, so someone who already has the $1,000
    /// and no debt clears levels 1 and 2 on day one. A level is done as soon as its money
    /// target is met, and pays its completion points the first time. If the target stops
    /// being met, the level reopens and those points come off; completing it again pays
    /// nothing more. The streak doesn't gate levels; it only drives the daily multiplier.
    /// </summary>
    public async Task<LevelResponse> UpdateLevelAsync(Caller caller, int levelNumber, UpdateLevelRequest request)
    {
        if (levelNumber is < 1 or > 7) throw ApiException.BadRequest("level must be 1 to 7.");
        if (request.TargetCents < 0 || request.ProgressCents < 0) throw ApiException.BadRequest("Amounts can't be negative.");

        var user = await GetOrCreateUserAsync(caller);
        var levels = await store.GetLevelsAsync(user.Id);
        var before = levels.Single(l => l.Level == levelNumber);

        var target = request.TargetCents ?? before.TargetCents ?? LevelRules.DefaultTargetCents(levelNumber);
        var progress = request.ProgressCents ?? before.ProgressCents;
        var amountsChanged = request.TargetCents is not null || request.ProgressCents is not null;
        // A level that isn't done finishes when this request marks it done or the saved
        // amount reaches the target; its stored money_done is ignored, since it may be left
        // over from the old 30-day rule. A done level stays done until marked not done or,
        // with a target, the saved amount falls below it.
        var moneyDone = before.Status != LevelStatus.Done
            ? request.MoneyDone == true || LevelRules.ReachedTarget(target, progress)
            : request.MoneyDone ?? (amountsChanged && target is > 0 ? LevelRules.ReachedTarget(target, progress) : true);

        var (after, _) = await ApplyLevelAsync(user, levels,
            before with { TargetCents = target, ProgressCents = progress, MoneyDone = moneyDone });
        return ToResponse(after.Single(l => l.Level == levelNumber));
    }

    /// <summary>
    /// Go back to a finished level (e.g. the emergency fund was spent on an emergency).
    /// The level and every finished level after it reopen (amounts kept; this level's
    /// saved amount becomes request.ProgressCents, 0 when omitted, below its target). The
    /// completion points they hold come off as one level_reopened event, and finishing
    /// them again pays those points again. A level whose points were already clawed back
    /// (its target fell below) still never pays twice.
    /// </summary>
    public async Task<ReopenedResponse> ReopenLevelAsync(Caller caller, int levelNumber, ReopenRequest? request)
    {
        if (levelNumber is < 1 or > 7) throw ApiException.BadRequest("level must be 1 to 7.");
        var left = request?.ProgressCents ?? 0;
        if (left < 0) throw ApiException.BadRequest("Amounts can't be negative.");

        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var levels = await store.GetLevelsAsync(user.Id);
        var level = levels.Single(l => l.Level == levelNumber);
        if (level.Status != LevelStatus.Done)
            throw ApiException.Conflict("level_not_done", "Only a finished level can be reopened.");
        if (LevelRules.ReachedTarget(level.TargetCents ?? LevelRules.DefaultTargetCents(level.Level), left))
            throw ApiException.BadRequest("What's left must be less than the target, or the level would be finished again.");

        var reopened = levels.Where(l => l.Level >= levelNumber && l.Status == LevelStatus.Done).ToList();
        var pointsLost = reopened.Where(l => l.Payout == Payout.Paid).Sum(l => l.CompletionPoints);
        var withReopened = levels.Select(l => !reopened.Contains(l) ? l : l with
        {
            Status = LevelStatus.Upcoming,
            MoneyDone = false,
            CompletedAt = null,
            ProgressCents = l.Level == levelNumber ? left : l.ProgressCents,
            StartedOn = l.Level == levelNumber ? today : null,
            Payout = l.Payout == Payout.Paid ? Payout.None : l.Payout, // taken back now, so it pays again
        }).ToList();

        var takeBack = pointsLost == 0 ? null
            : new PointEvent(0, user.Id, today, Kinds.LevelReopened, -pointsLost, 1.00m, -pointsLost, null, NowUtc);
        var after = WithActiveLevel(withReopened, today);
        await store.SaveLevelsAsync(user.Id, after.Where((l, i) => l != levels[i]).ToList(), takeBack);
        return new ReopenedResponse(after.Select(ToResponse).ToList(), pointsLost, await store.SumPointsAsync(user.Id));
    }

    /// <summary>The lowest level that isn't done is active; the rest that aren't done are upcoming.</summary>
    private static List<UserLevel> WithActiveLevel(IReadOnlyList<UserLevel> levels, DateOnly today)
    {
        var activeLevel = levels.FirstOrDefault(l => l.Status != LevelStatus.Done)?.Level;
        return levels.Select(l =>
            l.Status == LevelStatus.Done ? l
            : l.Level == activeLevel ? l with { Status = LevelStatus.Active, StartedOn = l.StartedOn ?? today }
            : l with { Status = LevelStatus.Upcoming }).ToList();
    }

    /// <summary>
    /// Applies one level's new amounts and moneyDone: completes it (paying its points the
    /// first time) or reopens it (taking them back if it holds them), then sets the lowest
    /// level not done as active. Saves the levels and any point event in one transaction.
    /// </summary>
    private async Task<(IReadOnlyList<UserLevel> Levels, PointEvent? PointEvent)> ApplyLevelAsync(
        User user, IReadOnlyList<UserLevel> levels, UserLevel level)
    {
        var today = UserClock.Today(Now, user.TimeZone);
        var wasDone = levels.Single(l => l.Level == level.Level).Status == LevelStatus.Done;
        PointEvent? pointEvent = null;

        if (level.MoneyDone && !wasDone)
        {
            level = level with { Status = LevelStatus.Done, CompletedAt = NowUtc };
            if (level.Payout == Payout.None)
            {
                level = level with { Payout = Payout.Paid };
                pointEvent = new PointEvent(
                    0, user.Id, today, Kinds.LevelComplete, level.CompletionPoints, 1.00m, level.CompletionPoints, null, NowUtc);
            }
        }
        else if (!level.MoneyDone && wasDone)
        {
            level = level with { Status = LevelStatus.Upcoming, CompletedAt = null };
            if (level.Payout == Payout.Paid)
            {
                level = level with { Payout = Payout.ClawedBack };
                pointEvent = new PointEvent(
                    0, user.Id, today, Kinds.LevelReopened, -level.CompletionPoints, 1.00m, -level.CompletionPoints, null, NowUtc);
            }
        }

        var after = WithActiveLevel(levels.Select(l => l.Level == level.Level ? level : l).ToList(), today);

        var changed = after.Where((l, i) => l.Level == level.Level || l != levels[i]).ToList();
        await store.SaveLevelsAsync(user.Id, changed, pointEvent);
        return (after, pointEvent);
    }

    private static LevelResponse ToResponse(UserLevel l) =>
        new(l.Level, l.Name, l.Status, l.CompletionPoints, l.TargetCents ?? LevelRules.DefaultTargetCents(l.Level),
            l.ProgressCents, l.MoneyDone, l.CompletedAt, l.Payout);

    // ---- today --------------------------------------------------------------------------

    public async Task<TodayResponse> GetTodayAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var log = (await store.GetDayLogsAsync(user.Id, today, today)).GetValueOrDefault(today) ?? DayLog.Empty(today);
        var waiting = (await store.GetUrgesAsync(user.Id, UrgeStatus.Waiting)).Count;
        var points = await store.SumPointsAsync(user.Id, today, today);
        return new TodayResponse(today, log.CheckedIn, log.CleanDay, log.GoalFirst, waiting, points);
    }

    public async Task<AwardResponse> CheckInAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var logs = await LoadLogsAsync(user.Id, today);

        var log = logs.GetValueOrDefault(today) ?? DayLog.Empty(today);
        if (!log.CheckedIn)
        {
            log = log with { CheckedIn = true };
            await store.SaveDayLogAsync(user.Id, log);
            logs[today] = log;
        }

        var streak = StreakRules.Compute(today, logs);
        foreach (var day in streak.FreezesToUse)
            await store.SaveDayLogAsync(user.Id, (logs.GetValueOrDefault(day) ?? DayLog.Empty(day)) with { FreezeUsed = true });

        return await AwardDailyAsync(user, today, Kinds.Checkin, PointRules.Checkin, streak);
    }

    public async Task<AwardResponse> CleanDayAsync(Caller caller, CleanDayRequest request)
    {
        if (request.Clean is not { } clean) throw ApiException.BadRequest("clean is required.");

        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var logs = await LoadLogsAsync(user.Id, today);
        var log = logs.GetValueOrDefault(today) ?? DayLog.Empty(today);
        var streak = StreakRules.Compute(today, logs);

        if (!clean)
        {
            await store.SaveDayLogAsync(user.Id, log with { CleanDay = false });
            var multiplier = PointRules.Multiplier(streak.Days);
            return new AwardResponse(false, PointRules.CleanDay, (double)multiplier, 0, await store.SumPointsAsync(user.Id));
        }

        if (await BoughtAnUrgeTodayAsync(user, today))
            throw ApiException.Conflict("urge_bought_today", "An urge was bought today, so today isn't a clean day.");

        await store.SaveDayLogAsync(user.Id, log with { CleanDay = true });
        return await AwardDailyAsync(user, today, Kinds.CleanDay, PointRules.CleanDay, streak);
    }

    public async Task<AwardResponse> GoalFirstAsync(Caller caller, GoalFirstRequest request)
    {
        if (request.Action is not ("moved" or "nothing")) throw ApiException.BadRequest("action must be \"moved\" or \"nothing\".");

        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var logs = await LoadLogsAsync(user.Id, today);
        var log = logs.GetValueOrDefault(today) ?? DayLog.Empty(today);
        if (log.GoalFirst is null) await store.SaveDayLogAsync(user.Id, log with { GoalFirst = request.Action });

        return await AwardDailyAsync(user, today, Kinds.GoalFirst, PointRules.GoalFirst, StreakRules.Compute(today, logs));
    }

    /// <summary>Awards once per day; a second call reports the first award with awarded = false.</summary>
    private async Task<AwardResponse> AwardDailyAsync(User user, DateOnly today, string kind, int basePoints, Streak streak)
    {
        var existing = await store.FindDailyEventAsync(user.Id, today, kind);
        if (existing is null)
        {
            var multiplier = PointRules.Multiplier(streak.Days);
            var award = new PointEvent(0, user.Id, today, kind, basePoints, multiplier, PointRules.Apply(basePoints, multiplier), null, NowUtc);
            if (await store.TryAddPointEventAsync(award))
                return new AwardResponse(true, award.BasePoints, (double)award.Multiplier, award.Points, await store.SumPointsAsync(user.Id));

            existing = await store.FindDailyEventAsync(user.Id, today, kind); // lost a race to a parallel request
        }

        return new AwardResponse(false, existing!.BasePoints, (double)existing.Multiplier, existing.Points, await store.SumPointsAsync(user.Id));
    }

    private async Task<bool> BoughtAnUrgeTodayAsync(User user, DateOnly today)
    {
        var (start, end) = UserClock.DayBoundsUtc(today, user.TimeZone);
        return (await store.GetUrgesAsync(user.Id, UrgeStatus.Bought))
            .Any(u => u.DecidedAt is { } at && at >= start && at < end);
    }

    // ---- urges --------------------------------------------------------------------------

    public static ParseUrgeResponse ParseUrge(ParseUrgeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Transcript)) throw ApiException.BadRequest("transcript is required.");
        if (request.Transcript.Length > 500) throw ApiException.BadRequest("transcript can be at most 500 characters.");
        var (item, price) = UrgeParser.Parse(request.Transcript);
        return new ParseUrgeResponse(item, price);
    }

    public async Task<IReadOnlyList<UrgeResponse>> ListUrgesAsync(Caller caller, string? status)
    {
        if (status is not null && !UrgeStatus.All.Contains(status))
            throw ApiException.BadRequest("status must be waiting, skipped, bought or cancelled.");

        var user = await GetOrCreateUserAsync(caller);
        var delay = await GoalDelayEstimatorAsync(user);
        return (await store.GetUrgesAsync(user.Id, status)).Select(u => ToResponse(u, delay)).ToList();
    }

    public async Task<UrgeResponse> CreateUrgeAsync(Caller caller, CreateUrgeRequest request)
    {
        var item = request.Item?.Trim();
        if (string.IsNullOrEmpty(item) || item.Length > 120) throw ApiException.BadRequest("item must be 1 to 120 characters.");
        if (request.PriceCents < 0) throw ApiException.BadRequest("priceCents can't be negative.");
        if (request.Transcript?.Length > 500) throw ApiException.BadRequest("transcript can be at most 500 characters.");

        var user = await GetOrCreateUserAsync(caller);
        var now = NowUtc;
        var urge = new Urge(Guid.NewGuid(), item, request.PriceCents, request.Transcript, UrgeStatus.Waiting, now, now.AddHours(24), null);
        await store.AddUrgeAsync(user.Id, urge);
        return ToResponse(urge, await GoalDelayEstimatorAsync(user));
    }

    public async Task<UrgeResponse> DecideUrgeAsync(Caller caller, Guid urgeId, UrgeDecisionRequest request)
    {
        if (request.Decision is not ("skip" or "buy" or "cancel")) throw ApiException.BadRequest("decision must be skip, buy or cancel.");

        var user = await GetOrCreateUserAsync(caller);
        var urge = await store.GetUrgeAsync(user.Id, urgeId) ?? throw ApiException.NotFound("No such urge.");
        if (urge.Status != UrgeStatus.Waiting) throw ApiException.Conflict("already_decided", "This urge has already been decided.");

        var now = NowUtc;
        if (request.Decision != "cancel" && now < urge.DecideAfter)
            throw ApiException.Conflict("still_waiting", "The 24-hour wait isn't over yet.");

        var today = UserClock.Today(Now, user.TimeZone);
        switch (request.Decision)
        {
            case "skip":
                urge = urge with { Status = UrgeStatus.Skipped, DecidedAt = now };
                await store.UpdateUrgeAsync(user.Id, urge);
                await store.TryAddPointEventAsync(new PointEvent(
                    0, user.Id, today, Kinds.UrgeSkipped, PointRules.UrgeSkipped, 1.00m, PointRules.UrgeSkipped, urge.Id, now));
                break;

            case "buy":
                urge = urge with { Status = UrgeStatus.Bought, DecidedAt = now };
                await store.UpdateUrgeAsync(user.Id, urge);
                // Buying makes today not clean, and takes back today's clean-day points.
                var log = (await store.GetDayLogsAsync(user.Id, today, today)).GetValueOrDefault(today) ?? DayLog.Empty(today);
                await store.SaveDayLogAsync(user.Id, log with { CleanDay = false });
                if (await store.FindDailyEventAsync(user.Id, today, Kinds.CleanDay) is { } cleanDayAward)
                    await store.DeletePointEventAsync(cleanDayAward.Id);
                break;

            default:
                urge = urge with { Status = UrgeStatus.Cancelled, DecidedAt = now };
                await store.UpdateUrgeAsync(user.Id, urge);
                break;
        }

        return ToResponse(urge, await GoalDelayEstimatorAsync(user));
    }

    /// <summary>
    /// Days that spending priceCents would push back the active level's target, at the
    /// rate the user has saved since the level started. Null without enough to go on.
    /// </summary>
    private async Task<Func<long?, int?>> GoalDelayEstimatorAsync(User user)
    {
        var today = UserClock.Today(Now, user.TimeZone);
        var active = (await store.GetLevelsAsync(user.Id)).FirstOrDefault(l => l.Status == LevelStatus.Active);
        return price => EstimateGoalDelayDays(active, today, price);
    }

    public static int? EstimateGoalDelayDays(UserLevel? active, DateOnly today, long? priceCents)
    {
        if (active is not { ProgressCents: > 0, StartedOn: { } started } || priceCents is not > 0) return null;
        var elapsed = Math.Max(1, today.DayNumber - started.DayNumber);
        var perDay = (decimal)active.ProgressCents.Value / elapsed;
        return (int)Math.Ceiling(priceCents.Value / perDay);
    }

    private static UrgeResponse ToResponse(Urge u, Func<long?, int?> goalDelay) =>
        new(u.Id, u.Item, u.PriceCents, u.Status, u.LoggedAt, u.DecideAfter, u.DecidedAt, goalDelay(u.PriceCents));

    // ---- points -------------------------------------------------------------------------

    public async Task<PointsResponse> GetPointsAsync(Caller caller)
    {
        var user = await GetOrCreateUserAsync(caller);
        var today = UserClock.Today(Now, user.TimeZone);
        var (streak, logs) = await LoadStreakAsync(user.Id, today);
        return new PointsResponse(
            await store.SumPointsAsync(user.Id),
            await store.SumPointsAsync(user.Id, MonthStart(today)),
            streak.Days,
            (double)PointRules.Multiplier(streak.Days),
            StreakRules.FreezesLeft(today, logs, streak));
    }

    private async Task<Dictionary<DateOnly, DayLog>> LoadLogsAsync(Guid userId, DateOnly today) =>
        new(await store.GetDayLogsAsync(userId, today.AddDays(-StreakRules.LookbackDays - 1), today));

    private async Task<(Streak Streak, Dictionary<DateOnly, DayLog> Logs)> LoadStreakAsync(Guid userId, DateOnly today)
    {
        var logs = await LoadLogsAsync(userId, today);
        return (StreakRules.Compute(today, logs), logs);
    }

    private static DateOnly MonthStart(DateOnly day) => new(day.Year, day.Month, 1);

    // ---- circle -------------------------------------------------------------------------

    public async Task<IReadOnlyList<CircleMemberResponse>> GetLeaderboardAsync(Caller caller, string? period)
    {
        period ??= "month";
        if (period is not ("month" or "all")) throw ApiException.BadRequest("period must be month or all.");
        var me = await GetOrCreateUserAsync(caller);
        return await LeaderboardAsync(me, period);
    }

    private async Task<IReadOnlyList<CircleMemberResponse>> LeaderboardAsync(User me, string period)
    {
        var ids = (await store.GetOwnersVisibleToAsync(me.Id)).Append(me.Id).Distinct().ToList();
        var users = await store.GetUsersAsync(ids);
        DateOnly? from = period == "month" ? MonthStart(UserClock.Today(Now, me.TimeZone)) : null;
        var points = await store.SumPointsByUserAsync(ids, from);
        var levels = await store.GetCurrentLevelsAsync(ids);

        var rows = new List<(User User, int Points, int Level, int Streak)>();
        foreach (var user in users)
        {
            var (streak, _) = await LoadStreakAsync(user.Id, UserClock.Today(Now, user.TimeZone));
            rows.Add((user, points.GetValueOrDefault(user.Id), levels.GetValueOrDefault(user.Id, 1), streak.Days));
        }

        var ordered = rows.OrderByDescending(r => r.Points).ThenBy(r => r.User.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        var result = new List<CircleMemberResponse>();
        for (var i = 0; i < ordered.Count; i++)
        {
            // Equal points share a rank (1, 2, 2, 4).
            var rank = i > 0 && ordered[i].Points == ordered[i - 1].Points ? result[i - 1].Rank : i + 1;
            var r = ordered[i];
            result.Add(new CircleMemberResponse(r.User.Id, r.User.DisplayName, rank, r.Points, r.Level, r.Streak, r.User.Id == me.Id));
        }

        return result;
    }

    public async Task<IReadOnlyList<FeedItemResponse>> GetFeedAsync(Caller caller, int? limit)
    {
        var take = limit ?? 20;
        if (take is < 1 or > 50) throw ApiException.BadRequest("limit must be 1 to 50.");
        var me = await GetOrCreateUserAsync(caller);
        return (await store.GetFeedAsync(me.Id, take))
            .Select(f => new FeedItemResponse(f.UserId, f.DisplayName, f.Kind, f.Points, f.At))
            .ToList();
    }

    public async Task<CircleProfileResponse> GetProfileAsync(Caller caller, Guid userId)
    {
        var me = await GetOrCreateUserAsync(caller);
        // Someone who doesn't share with me gets the same 404 as someone who doesn't exist.
        if (userId != me.Id && !await store.CanSeeAsync(me.Id, userId)) throw ApiException.NotFound();

        var member = (await LeaderboardAsync(me, "month")).SingleOrDefault(m => m.UserId == userId) ?? throw ApiException.NotFound();
        var levelName = (await store.GetLevelsAsync(userId)).Single(l => l.Level == member.Level).Name;

        var theirCircle = (await store.GetOwnersVisibleToAsync(userId)).Where(id => id != me.Id).ToList();
        var mine = (await store.GetOwnersVisibleToAsync(me.Id)).ToHashSet();
        var sharedIds = theirCircle.Where(mine.Contains).ToList();
        var shared = (await store.GetUsersAsync(sharedIds))
            .Select(u => new Connection(u.Id, u.DisplayName))
            .OrderBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new CircleProfileResponse(
            member.UserId, member.DisplayName, member.Rank, member.Points, member.Level, member.StreakDays, member.IsMe,
            levelName, shared, theirCircle.Count - shared.Count);
    }

    public async Task RemovePersonAsync(Caller caller, Guid userId)
    {
        var me = await GetOrCreateUserAsync(caller);
        await store.RemoveLinksAsync(me.Id, userId);
    }

    public async Task<InviteResponse> CreateInviteAsync(Caller caller)
    {
        var me = await GetOrCreateUserAsync(caller);
        var now = NowUtc;
        var invite = new Invite(InviteCodes.New(), me.Id, now, now.Add(InviteCodes.Lifetime), 1, 0);
        await store.AddInviteAsync(invite);
        return new InviteResponse(invite.Code, invite.ExpiresAt);
    }

    public async Task<CircleMemberResponse> RedeemInviteAsync(Caller caller, string code, RedeemRequest? request)
    {
        var me = await GetOrCreateUserAsync(caller);
        code = InviteCodes.Normalize(code);
        var now = NowUtc;

        var invite = await store.GetInviteAsync(code);
        if (invite is null || invite.OwnerId == me.Id || !await store.TryUseInviteAsync(code, now))
            throw ApiException.NotFound("Unknown, used up or expired code.");

        await store.SaveAcceptedLinkAsync(invite.OwnerId, me.Id, now);
        if (request?.ShareBack ?? true) await store.SaveAcceptedLinkAsync(me.Id, invite.OwnerId, now);

        return (await LeaderboardAsync(me, "month")).Single(m => m.UserId == invite.OwnerId);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
