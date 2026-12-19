using Microsoft.Extensions.Time.Testing;
using Penzy.Api.Domain;
using Penzy.Api.Errors;

namespace Penzy.Api.Tests;

public class ServiceTests
{
    // 18:00 UTC = 10:00 in Vancouver (the default time zone), Dec 17.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero));
    private readonly InMemoryStore _store = new();
    private readonly PenzyService _service;

    private static readonly Caller Ana = new("oid-ana", "Ana");
    private static readonly Caller Ben = new("oid-ben", "Ben");
    private static readonly Caller Cy = new("oid-cy", "Cy");
    private static readonly DateOnly Today = new(2026, 12, 17);

    public ServiceTests()
    {
        _store.Clock = _clock;
        _service = new PenzyService(_store, _clock);
    }

    private async Task<Guid> IdOf(Caller c) => (await _service.GetMeAsync(c)).Id;

    private async Task SeedStreak(Caller c, int days)
    {
        var id = await IdOf(c);
        for (var n = 1; n <= days; n++)
            _store.SeedDay(id, DayLog.Empty(Today.AddDays(-n)) with { CheckedIn = true });
    }

    private static async Task<ApiException> Fails(Func<Task> call) => await Assert.ThrowsAsync<ApiException>(call);

    // ---- me ---------------------------------------------------------------------------

    [Fact]
    public async Task First_call_creates_the_user_on_level_1()
    {
        var me = await _service.GetMeAsync(Ana);
        Assert.Equal("Ana", me.DisplayName);
        Assert.Equal("America/Vancouver", me.TimeZone);
        Assert.Equal(1, me.ActiveLevel);
        Assert.Equal(me.Id, (await _service.GetMeAsync(Ana)).Id);

        var roadmap = await _service.GetRoadmapAsync(Ana);
        Assert.Equal(7, roadmap.Count);
        Assert.Equal(LevelStatus.Active, roadmap[0].Status);
        Assert.All(roadmap.Skip(1), l => Assert.Equal(LevelStatus.Upcoming, l.Status));
    }

    [Fact]
    public async Task Patch_me_validates_name_and_time_zone()
    {
        var me = await _service.UpdateMeAsync(Ana, new UpdateMeRequest("Ana B", "America/Toronto"));
        Assert.Equal(("Ana B", "America/Toronto"), (me.DisplayName, me.TimeZone));
        await Fails(() => _service.UpdateMeAsync(Ana, new UpdateMeRequest(" ", null)));
        await Fails(() => _service.UpdateMeAsync(Ana, new UpdateMeRequest(new string('x', 81), null)));
        await Fails(() => _service.UpdateMeAsync(Ana, new UpdateMeRequest(null, "Nowhere/Town")));
    }

    [Fact]
    public async Task Sharing_put_changes_only_the_fields_sent()
    {
        Assert.Equal(new SharingBody(true, true, false), await _service.GetSharingAsync(Ana));
        Assert.Equal(new SharingBody(true, true, true), await _service.PutSharingAsync(Ana, new SharingBody(null, null, true)));
    }

    // ---- today and points -------------------------------------------------------------

    [Fact]
    public async Task Check_in_awards_once_a_day()
    {
        var first = await _service.CheckInAsync(Ana);
        Assert.Equal((true, 10, 1.0, 10, 10), (first.Awarded, first.BasePoints, first.Multiplier, first.Points, first.TotalPoints));

        var again = await _service.CheckInAsync(Ana);
        Assert.Equal((false, 10, 10), (again.Awarded, again.Points, again.TotalPoints));

        var today = await _service.GetTodayAsync(Ana);
        Assert.True(today.CheckedIn);
        Assert.Equal(10, today.PointsToday);
        Assert.Equal(Today, today.Day);
    }

    [Fact]
    public async Task Streak_multiplier_applies_to_daily_points_only()
    {
        await SeedStreak(Ana, 6); // 7 with today's check-in
        var checkin = await _service.CheckInAsync(Ana);
        Assert.Equal((1.5, 15), (checkin.Multiplier, checkin.Points));

        var goal = await _service.GoalFirstAsync(Ana, new GoalFirstRequest("moved"));
        Assert.Equal(75, goal.Points);

        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", 20_000, null));
        _clock.Advance(TimeSpan.FromHours(24));
        await _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("skip"));
        Assert.Equal(25, _store.Events.Single(e => e.Kind == Kinds.UrgeSkipped).Points);

        var points = await _service.GetPointsAsync(Ana);
        Assert.Equal((7, 1.5, 115), (points.StreakDays, points.Multiplier, points.Total));
    }

    [Fact]
    public async Task Thirty_day_streak_doubles_points()
    {
        await SeedStreak(Ana, 29);
        Assert.Equal(20, (await _service.CheckInAsync(Ana)).Points);
    }

    [Fact]
    public async Task Check_in_records_the_freeze_for_a_single_missed_day()
    {
        var id = await IdOf(Ana);
        foreach (var n in new[] { 1, 3, 4 })
            _store.SeedDay(id, DayLog.Empty(Today.AddDays(-n)) with { CheckedIn = true });

        await _service.CheckInAsync(Ana);

        var points = await _service.GetPointsAsync(Ana);
        Assert.Equal(4, points.StreakDays);
        Assert.Equal(0, points.FreezesLeftThisMonth);
        var frozen = await _store.GetDayLogsAsync(id, Today.AddDays(-2), Today.AddDays(-2));
        Assert.True(frozen[Today.AddDays(-2)].FreezeUsed);
    }

    [Fact]
    public async Task Clean_day_false_awards_nothing()
    {
        var award = await _service.CleanDayAsync(Ana, new CleanDayRequest(false));
        Assert.False(award.Awarded);
        Assert.Equal(0, award.Points);
        Assert.False((await _service.GetTodayAsync(Ana)).CleanDay);
    }

    [Fact]
    public async Task Buying_an_urge_blocks_and_takes_back_the_clean_day()
    {
        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", 20_000, null));
        _clock.Advance(TimeSpan.FromHours(24)); // Dec 18, 10:00 local

        Assert.True((await _service.CleanDayAsync(Ana, new CleanDayRequest(true))).Awarded);
        await _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("buy"));

        Assert.False((await _service.GetTodayAsync(Ana)).CleanDay);
        Assert.Equal(0, (await _service.GetPointsAsync(Ana)).Total);
        var e = await Fails(() => _service.CleanDayAsync(Ana, new CleanDayRequest(true)));
        Assert.Equal((409, "urge_bought_today"), (e.Status, e.Code));
    }

    [Fact]
    public async Task Goal_first_needs_a_valid_action()
    {
        await Fails(() => _service.GoalFirstAsync(Ana, new GoalFirstRequest("maybe")));
        Assert.Equal(50, (await _service.GoalFirstAsync(Ana, new GoalFirstRequest("nothing"))).Points);
        Assert.Equal("nothing", (await _service.GetTodayAsync(Ana)).GoalFirst);
    }

    [Fact]
    public async Task Today_follows_the_users_time_zone()
    {
        await _service.UpdateMeAsync(Ana, new UpdateMeRequest(null, "Asia/Tokyo")); // 03:00 on Dec 18 there
        Assert.Equal(new DateOnly(2026, 12, 18), (await _service.GetTodayAsync(Ana)).Day);
    }

    // ---- urges ------------------------------------------------------------------------

    [Fact]
    public async Task Urge_waits_24_hours_before_skip_or_buy()
    {
        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("  Jacket ", 20_000, "buy a jacket"));
        Assert.Equal(("Jacket", UrgeStatus.Waiting), (urge.Item, urge.Status));
        Assert.Equal(urge.LoggedAt.AddHours(24), urge.DecideAfter);
        Assert.Equal(1, (await _service.GetTodayAsync(Ana)).WaitingUrges);

        var early = await Fails(() => _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("skip")));
        Assert.Equal((409, "still_waiting"), (early.Status, early.Code));

        _clock.Advance(TimeSpan.FromHours(24));
        var skipped = await _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("skip"));
        Assert.Equal(UrgeStatus.Skipped, skipped.Status);
        Assert.NotNull(skipped.DecidedAt);

        var twice = await Fails(() => _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("skip")));
        Assert.Equal("already_decided", twice.Code);
        Assert.Equal(25, (await _service.GetPointsAsync(Ana)).Total);
    }

    [Fact]
    public async Task Cancel_works_any_time_while_waiting_and_awards_nothing()
    {
        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", null, null));
        Assert.Equal(UrgeStatus.Cancelled, (await _service.DecideUrgeAsync(Ana, urge.Id, new UrgeDecisionRequest("cancel"))).Status);
        Assert.Empty(_store.Events);
    }

    [Fact]
    public async Task Urges_are_private_to_their_owner()
    {
        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", null, null));
        var e = await Fails(() => _service.DecideUrgeAsync(Ben, urge.Id, new UrgeDecisionRequest("cancel")));
        Assert.Equal(404, e.Status);
        Assert.Empty(await _service.ListUrgesAsync(Ben, null));
    }

    [Fact]
    public async Task Urge_list_filters_by_status()
    {
        var a = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("A", null, null));
        await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("B", null, null));
        await _service.DecideUrgeAsync(Ana, a.Id, new UrgeDecisionRequest("cancel"));
        Assert.Equal(["B"], (await _service.ListUrgesAsync(Ana, "waiting")).Select(u => u.Item));
        await Fails(() => _service.ListUrgesAsync(Ana, "maybe"));
    }

    [Fact]
    public async Task Urge_validation()
    {
        await Fails(() => _service.CreateUrgeAsync(Ana, new CreateUrgeRequest(" ", null, null)));
        await Fails(() => _service.CreateUrgeAsync(Ana, new CreateUrgeRequest(new string('x', 121), null, null)));
        await Fails(() => _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", -1, null)));
        await Fails(() => _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", null, new string('x', 501))));
    }

    [Fact]
    public async Task Goal_delay_uses_the_saving_rate_since_the_level_started()
    {
        await _service.GetMeAsync(Ana);            // level 1 starts today, Dec 17
        _clock.Advance(TimeSpan.FromDays(20));     // Jan 6

        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 40_000, null)); // $400 in 20 days = $20/day
        var urge = await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Jacket", 25_000, null)); // $250
        Assert.Equal(13, urge.GoalDelayDays); // 12.5 rounded up

        Assert.Null((await _service.CreateUrgeAsync(Ana, new CreateUrgeRequest("Mystery", null, null))).GoalDelayDays);
    }

    [Fact]
    public void Goal_delay_is_null_without_progress() =>
        Assert.Null(PenzyService.EstimateGoalDelayDays(
            new UserLevel(1, "x", LevelStatus.Active, 0, 100, 0, false, Today, null, Payout.None), Today, 5_000));

    // ---- levels -----------------------------------------------------------------------

    [Fact]
    public async Task Level_updates_reject_bad_input()
    {
        await Fails(() => _service.UpdateLevelAsync(Ana, 8, new UpdateLevelRequest(1, null, null)));
        await Fails(() => _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(-5, null, null)));
    }

    [Fact]
    public async Task Meeting_the_target_completes_the_level_without_a_streak()
    {
        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 100_000, null));
        Assert.Equal((LevelStatus.Done, true, Payout.Paid), (level.Status, level.MoneyDone, level.Payout));
        Assert.NotNull(level.CompletedAt);

        Assert.Equal(2, (await _service.GetMeAsync(Ana)).ActiveLevel);
        var completion = _store.Events.Single(e => e.Kind == Kinds.LevelComplete);
        Assert.Equal((500, 1.00m), (completion.Points, completion.Multiplier));
    }

    [Fact]
    public async Task A_money_done_flag_left_from_the_old_rule_does_not_finish_the_level()
    {
        var id = (await _service.GetMeAsync(Ana)).Id;
        var stale = (await _store.GetLevelsAsync(id))[0] with { MoneyDone = true };
        await _store.SaveLevelAsync(id, stale);

        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 25_000, null));

        Assert.Equal((LevelStatus.Active, false, 25_000L), (level.Status, level.MoneyDone, level.ProgressCents!.Value));
        Assert.DoesNotContain(_store.Events, e => e.Kind == Kinds.LevelComplete);
    }

    [Fact]
    public async Task Level_1_has_a_1000_dollar_target_until_one_is_set()
    {
        var roadmap = await _service.GetRoadmapAsync(Ana);
        Assert.Equal(100_000L, roadmap[0].TargetCents);
        Assert.Null(roadmap[1].TargetCents);

        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 25_000, null));
        Assert.Equal((LevelStatus.Active, 100_000L, 25_000L), (level.Status, level.TargetCents!.Value, level.ProgressCents!.Value));

        level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 100_000, null));
        Assert.Equal(LevelStatus.Done, level.Status);
    }

    [Fact]
    public async Task A_zero_target_never_completes_the_level()
    {
        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(0, 5_000, null));
        Assert.Equal((LevelStatus.Active, false), (level.Status, level.MoneyDone));
        Assert.Empty(_store.Events);
    }

    [Fact]
    public async Task Progress_below_the_target_keeps_the_level_active()
    {
        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 40_000, null));
        Assert.Equal((LevelStatus.Active, false), (level.Status, level.MoneyDone));
        Assert.Empty(_store.Events);
    }

    [Fact]
    public async Task Several_levels_can_complete_on_day_one()
    {
        await _service.UpdateLevelAsync(Ana, 2, new UpdateLevelRequest(null, null, true)); // debt free already
        Assert.Equal(1, (await _service.GetMeAsync(Ana)).ActiveLevel);

        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 120_000, null));
        var roadmap = await _service.GetRoadmapAsync(Ana);
        Assert.Equal([LevelStatus.Done, LevelStatus.Done, LevelStatus.Active], roadmap.Take(3).Select(l => l.Status));
        Assert.Equal(3, (await _service.GetMeAsync(Ana)).ActiveLevel);
        Assert.Equal(1_500, _store.Events.Where(e => e.Kind == Kinds.LevelComplete).Sum(e => e.Points));
    }

    [Fact]
    public async Task Falling_below_the_target_reopens_the_level_and_takes_the_points_back_once()
    {
        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(100_000, 100_000, null));

        var reopened = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 60_000, null));
        Assert.Equal((LevelStatus.Active, false, Payout.ClawedBack), (reopened.Status, reopened.MoneyDone, reopened.Payout));
        Assert.Null(reopened.CompletedAt);
        Assert.Equal(-500, _store.Events.Single(e => e.Kind == Kinds.LevelReopened).Points);
        Assert.Equal(0, _store.Events.Sum(e => e.Points));

        // Completing it again doesn't pay a second time, and reopening again takes nothing more.
        var again = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 100_000, null));
        Assert.Equal((LevelStatus.Done, Payout.ClawedBack), (again.Status, again.Payout));
        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, null, false));
        Assert.Single(_store.Events, e => e.Kind == Kinds.LevelComplete);
        Assert.Single(_store.Events, e => e.Kind == Kinds.LevelReopened);
        Assert.Equal(0, _store.Events.Sum(e => e.Points));
    }

    [Fact]
    public async Task A_reopened_lower_level_becomes_active_again()
    {
        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, null, true));
        await _service.UpdateLevelAsync(Ana, 2, new UpdateLevelRequest(null, null, true));
        Assert.Equal(3, (await _service.GetMeAsync(Ana)).ActiveLevel);

        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, null, false));
        var roadmap = await _service.GetRoadmapAsync(Ana);
        Assert.Equal([LevelStatus.Active, LevelStatus.Done, LevelStatus.Upcoming], roadmap.Take(3).Select(l => l.Status));
    }

    [Fact]
    public async Task Level_reopens_stay_out_of_the_circle_feed()
    {
        await Link(Ana, Ben);
        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, null, true));
        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, null, false));
        var feed = await _service.GetFeedAsync(Ben, null);
        Assert.DoesNotContain(feed, f => f.Kind == Kinds.LevelReopened);
    }

    private async Task CompleteLevels(Caller who, int count)
    {
        await SeedStreak(who, 30);
        for (var n = 1; n <= count; n++)
            await _service.UpdateLevelAsync(who, n, new UpdateLevelRequest(100_000, 100_000, true));
    }

    [Fact]
    public async Task Going_back_reopens_the_level_and_the_later_ones_and_takes_their_points()
    {
        await CompleteLevels(Ana, 3); // 500 + 1,000 + 2,000 points; level 4 active
        await _service.UpdateLevelAsync(Ana, 4, new UpdateLevelRequest(50_000, 10_000, null));
        var before = (await _service.GetPointsAsync(Ana)).Total;

        var result = await _service.ReopenLevelAsync(Ana, 2, new ReopenRequest(40_000));

        Assert.Equal(3_000, result.PointsLost);
        Assert.Equal(before - 3_000, result.TotalPoints);
        Assert.Equal(result.TotalPoints, (await _service.GetPointsAsync(Ana)).Total);
        Assert.Equal(
            [LevelStatus.Done, LevelStatus.Active, LevelStatus.Upcoming, LevelStatus.Upcoming, LevelStatus.Upcoming, LevelStatus.Upcoming, LevelStatus.Upcoming],
            result.Levels.Select(l => l.Status));

        var two = result.Levels[1];
        Assert.False(two.MoneyDone);
        Assert.Null(two.CompletedAt);
        Assert.Equal((100_000L, 40_000L), (two.TargetCents!.Value, two.ProgressCents!.Value)); // what's left
        Assert.Equal((50_000L, 10_000L), (result.Levels[3].TargetCents!.Value, result.Levels[3].ProgressCents!.Value)); // amounts kept
        Assert.Equal((false, (DateTime?)null, Payout.None), (result.Levels[2].MoneyDone, result.Levels[2].CompletedAt, result.Levels[2].Payout));
        Assert.Equal(2, (await _service.GetMeAsync(Ana)).ActiveLevel);

        var takeBack = _store.Events.Single(e => e.Kind == Kinds.LevelReopened);
        Assert.Equal((-3_000, -3_000, 1.00m), (takeBack.Points, takeBack.BasePoints, takeBack.Multiplier));
        await Link(Ana, Ben); // Ben can see Ana's activity, but never that she went back
        var feed = await _service.GetFeedAsync(Ben, null);
        Assert.Contains(feed, f => f.Kind == Kinds.LevelComplete);
        Assert.DoesNotContain(feed, f => f.Kind == Kinds.LevelReopened);
    }

    [Fact]
    public async Task Finishing_a_level_again_after_going_back_earns_its_points_again()
    {
        await CompleteLevels(Ana, 1);
        var afterFirst = (await _service.GetPointsAsync(Ana)).Total;
        var reopened = await _service.ReopenLevelAsync(Ana, 1, null);
        Assert.Equal(0L, reopened.Levels[0].ProgressCents); // nothing left by default

        var level = await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 100_000, null));

        Assert.Equal((LevelStatus.Done, Payout.Paid), (level.Status, level.Payout));
        Assert.Equal(afterFirst, (await _service.GetPointsAsync(Ana)).Total);
        Assert.Equal(2, (await _service.GetMeAsync(Ana)).ActiveLevel);
    }

    [Fact]
    public async Task Going_back_never_repays_a_level_already_clawed_back()
    {
        await CompleteLevels(Ana, 2);                                                       // +1,500
        await _service.UpdateLevelAsync(Ana, 2, new UpdateLevelRequest(null, 50_000, null)); // -1,000, clawed
        await _service.UpdateLevelAsync(Ana, 2, new UpdateLevelRequest(null, 100_000, null)); // done again, no pay

        var result = await _service.ReopenLevelAsync(Ana, 1, null);
        Assert.Equal(500, result.PointsLost); // level 2 held no points
        Assert.Equal(Payout.ClawedBack, result.Levels[1].Payout);

        await _service.UpdateLevelAsync(Ana, 1, new UpdateLevelRequest(null, 100_000, null)); // +500 again
        await _service.UpdateLevelAsync(Ana, 2, new UpdateLevelRequest(null, null, true));    // nothing
        Assert.Equal(500, (await _service.GetPointsAsync(Ana)).Total);
    }

    [Fact]
    public async Task Only_a_finished_level_can_be_reopened()
    {
        await CompleteLevels(Ana, 1);
        Assert.Equal("level_not_done", (await Fails(() => _service.ReopenLevelAsync(Ana, 2, null))).Code); // active
        Assert.Equal("level_not_done", (await Fails(() => _service.ReopenLevelAsync(Ana, 3, null))).Code); // upcoming
        await Fails(() => _service.ReopenLevelAsync(Ana, 0, null));
        await Fails(() => _service.ReopenLevelAsync(Ana, 8, null));
        await Fails(() => _service.ReopenLevelAsync(Ana, 1, new ReopenRequest(-1)));
        await Fails(() => _service.ReopenLevelAsync(Ana, 1, new ReopenRequest(100_000))); // would be finished again
        Assert.DoesNotContain(_store.Events, e => e.Kind == Kinds.LevelReopened);
    }

    // ---- circle -----------------------------------------------------------------------

    private async Task Link(Caller owner, Caller redeemer, bool shareBack = true)
    {
        var invite = await _service.CreateInviteAsync(owner);
        await _service.RedeemInviteAsync(redeemer, invite.Code, new RedeemRequest(shareBack));
    }

    [Fact]
    public async Task Invite_links_both_ways_by_default()
    {
        var invite = await _service.CreateInviteAsync(Ana);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddDays(7), invite.ExpiresAt);

        var member = await _service.RedeemInviteAsync(Ben, invite.Code.ToLowerInvariant(), null);
        Assert.Equal(("Ana", false), (member.DisplayName, member.IsMe));

        Assert.Equal(2, (await _service.GetLeaderboardAsync(Ana, null)).Count);
        Assert.Equal(2, (await _service.GetLeaderboardAsync(Ben, null)).Count);
    }

    [Fact]
    public async Task Without_share_back_only_the_redeemer_sees_the_owner()
    {
        await Link(Ana, Ben, shareBack: false);
        Assert.Equal(2, (await _service.GetLeaderboardAsync(Ben, null)).Count);
        Assert.Single(await _service.GetLeaderboardAsync(Ana, null));
        var benId = await IdOf(Ben);
        var e = await Fails(() => _service.GetProfileAsync(Ana, benId));
        Assert.Equal(404, e.Status);
    }

    [Fact]
    public async Task Invite_codes_are_single_use_expire_and_cant_be_self_redeemed()
    {
        var invite = await _service.CreateInviteAsync(Ana);
        Assert.Equal(404, (await Fails(() => _service.RedeemInviteAsync(Ana, invite.Code, null))).Status);

        await _service.RedeemInviteAsync(Ben, invite.Code, null);
        Assert.Equal(404, (await Fails(() => _service.RedeemInviteAsync(Cy, invite.Code, null))).Status);

        var old = await _service.CreateInviteAsync(Ana);
        _clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(404, (await Fails(() => _service.RedeemInviteAsync(Cy, old.Code, null))).Status);
        Assert.Equal(404, (await Fails(() => _service.RedeemInviteAsync(Cy, "NOPE234567", null))).Status);
    }

    [Fact]
    public async Task Leaderboard_ranks_ties_together_and_has_no_money()
    {
        await Link(Ana, Ben);
        await Link(Ana, Cy);
        await _service.CheckInAsync(Ana);
        await _service.CheckInAsync(Ben);

        var board = await _service.GetLeaderboardAsync(Ana, "month");
        Assert.Equal([("Ana", 1, 10), ("Ben", 1, 10), ("Cy", 3, 0)], board.Select(m => (m.DisplayName, m.Rank, m.Points)));
        Assert.True(board[0].IsMe);
        Assert.DoesNotContain(typeof(CircleMemberResponse).GetProperties(), p => p.Name.Contains("Cents"));
        await Fails(() => _service.GetLeaderboardAsync(Ana, "week"));
    }

    [Fact]
    public async Task Month_leaderboard_ignores_last_months_points()
    {
        var id = await IdOf(Ana);
        await _store.TryAddPointEventAsync(new PointEvent(0, id, new DateOnly(2026, 11, 30), Kinds.GoalFirst, 50, 1, 50, null, default));
        Assert.Equal(0, (await _service.GetLeaderboardAsync(Ana, "month"))[0].Points);
        Assert.Equal(50, (await _service.GetLeaderboardAsync(Ana, "all"))[0].Points);
    }

    [Fact]
    public async Task Feed_follows_each_persons_sharing_settings()
    {
        await Link(Ana, Ben);
        await _service.CheckInAsync(Ben); // check-ins aren't shared by default
        await _service.GoalFirstAsync(Ben, new GoalFirstRequest("moved"));
        await _service.CleanDayAsync(Ben, new CleanDayRequest(true));
        await _service.CheckInAsync(Ana); // my own events never show

        Assert.Equal(["clean_day", "goal_first"], (await _service.GetFeedAsync(Ana, null)).Select(f => f.Kind).Order());

        await _service.PutSharingAsync(Ben, new SharingBody(null, false, true));
        Assert.Equal(["checkin", "clean_day"], (await _service.GetFeedAsync(Ana, null)).Select(f => f.Kind).Order());

        Assert.Single(await _service.GetFeedAsync(Ana, 1));
        await Fails(() => _service.GetFeedAsync(Ana, 51));
        await Fails(() => _service.GetFeedAsync(Ana, 0));
    }

    [Fact]
    public async Task Profile_shows_shared_and_hidden_connections()
    {
        var dee = new Caller("oid-dee", "Dee");
        await Link(Ana, Ben); // Ana <-> Ben
        await Link(Ben, Cy);  // Ben <-> Cy
        await Link(Ana, Cy);  // Ana <-> Cy
        await Link(Ben, dee); // Ben <-> Dee, whom Ana can't see

        var profile = await _service.GetProfileAsync(Ana, await IdOf(Ben));
        Assert.Equal("Ben", profile.DisplayName);
        Assert.Equal("$1,000 starter emergency fund", profile.LevelName);
        Assert.Equal(["Cy"], profile.SharedConnections.Select(c => c.DisplayName));
        Assert.Equal(1, profile.HiddenConnections);
    }

    [Fact]
    public async Task Strangers_and_unknown_ids_get_the_same_404()
    {
        await _service.GetMeAsync(Ben);
        var benId = await IdOf(Ben);
        var stranger = await Fails(() => _service.GetProfileAsync(Ana, benId));
        var nobody = await Fails(() => _service.GetProfileAsync(Ana, Guid.NewGuid()));
        Assert.Equal((stranger.Status, stranger.Code, stranger.Message), (nobody.Status, nobody.Code, nobody.Message));
    }

    [Fact]
    public async Task Removing_a_person_unlinks_both_ways()
    {
        await Link(Ana, Ben);
        await _service.RemovePersonAsync(Ana, await IdOf(Ben));
        Assert.Single(await _service.GetLeaderboardAsync(Ana, null));
        Assert.Single(await _service.GetLeaderboardAsync(Ben, null));
        await _service.RemovePersonAsync(Ana, Guid.NewGuid()); // no error for someone not linked
    }
}
