using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using Penzy.Api.Data;
using Penzy.Api.Domain;

namespace Penzy.Api.Tests;

/// <summary>Runs only when PENZY_TEST_SQL_SERVER and PENZY_TEST_SQL_DATABASE name a database.</summary>
public sealed class SqlFactAttribute : FactAttribute
{
    public SqlFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PENZY_TEST_SQL_SERVER")))
            Skip = "Set PENZY_TEST_SQL_SERVER and PENZY_TEST_SQL_DATABASE to run against Azure SQL.";
    }
}

/// <summary>
/// The whole service against a real database with db/schema.sql, signed in as the az
/// CLI user. Uses throwaway users and deletes them (and everything of theirs) at the end.
/// </summary>
public class SqlStoreTests
{
    [SqlFact]
    public async Task Full_flow_against_azure_sql()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SQL_SERVER"] = Environment.GetEnvironmentVariable("PENZY_TEST_SQL_SERVER"),
            ["SQL_DATABASE"] = Environment.GetEnvironmentVariable("PENZY_TEST_SQL_DATABASE"),
        }).Build();
        var connections = new SqlConnectionFactory(config);
        var store = new SqlPenzyStore(connections);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var service = new PenzyService(store, clock);

        var run = Guid.NewGuid().ToString("N")[..8];
        var ana = new Caller($"smoke-test-{run}-ana", "Smoke Ana");
        var ben = new Caller($"smoke-test-{run}-ben", "Smoke Ben");

        try
        {
            // Users, including two creates racing for the same person.
            var me = await service.GetMeAsync(ana);
            Assert.Equal(1, me.ActiveLevel);
            var raced = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => service.GetMeAsync(ben)));
            Assert.Single(raced.Select(r => r.Id).Distinct());

            Assert.Equal("America/Toronto", (await service.UpdateMeAsync(ana, new UpdateMeRequest(null, "America/Toronto"))).TimeZone);
            Assert.Equal(new SharingBody(true, true, true), await service.PutSharingAsync(ana, new SharingBody(null, null, true)));
            Assert.Equal(new SharingBody(true, true, true), await service.GetSharingAsync(ana));

            // Roadmap.
            var roadmap = await service.GetRoadmapAsync(ana);
            Assert.Equal(7, roadmap.Count);
            var level = await service.UpdateLevelAsync(ana, 1, new UpdateLevelRequest(100_000, 40_000, null));
            Assert.Equal((100_000L, 40_000L), (level.TargetCents!.Value, level.ProgressCents!.Value));
            var debtFree = await service.UpdateLevelAsync(ana, 2, new UpdateLevelRequest(null, null, true));
            Assert.Equal((LevelStatus.Done, Payout.Paid), (debtFree.Status, debtFree.Payout));
            var debtReopened = await service.UpdateLevelAsync(ana, 2, new UpdateLevelRequest(null, null, false));
            Assert.Equal((LevelStatus.Upcoming, Payout.ClawedBack), (debtReopened.Status, debtReopened.Payout));

            // Going back: pretend level 1 was finished, then reopen it (one transaction, negative points).
            var levels = await store.GetLevelsAsync(me.Id);
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            await store.SaveLevelAsync(me.Id, levels[0] with { Status = LevelStatus.Done, MoneyDone = true, CompletedAt = DateTime.UtcNow, Payout = Payout.Paid });
            await store.SaveLevelAsync(me.Id, levels[1] with { Status = LevelStatus.Active, StartedOn = day });
            await store.TryAddPointEventAsync(new PointEvent(0, me.Id, day, Kinds.LevelComplete, 500, 1.00m, 500, null, DateTime.UtcNow));
            var reopened = await service.ReopenLevelAsync(ana, 1, null);
            Assert.Equal((500, 0), (reopened.PointsLost, reopened.TotalPoints));
            Assert.Equal([LevelStatus.Active, LevelStatus.Upcoming], (await service.GetRoadmapAsync(ana)).Take(2).Select(l => l.Status));

            // Today and points; the second check-in hits the unique index.
            Assert.True((await service.CheckInAsync(ana)).Awarded);
            Assert.False((await service.CheckInAsync(ana)).Awarded);
            Assert.True((await service.CleanDayAsync(ana, new CleanDayRequest(true))).Awarded);
            Assert.Equal(50, (await service.GoalFirstAsync(ana, new GoalFirstRequest("moved"))).Points);
            var today = await service.GetTodayAsync(ana);
            Assert.Equal((true, true, "moved", 70), (today.CheckedIn, today.CleanDay, today.GoalFirst, today.PointsToday));

            // Urges.
            var skip = await service.CreateUrgeAsync(ana, new CreateUrgeRequest("Jacket", 25_000, "buy a jacket"));
            var buy = await service.CreateUrgeAsync(ana, new CreateUrgeRequest("Lamp", 5_000, null));
            Assert.Equal(2, (await service.ListUrgesAsync(ana, "waiting")).Count);
            clock.Advance(TimeSpan.FromHours(25));
            Assert.Equal(UrgeStatus.Skipped, (await service.DecideUrgeAsync(ana, skip.Id, new UrgeDecisionRequest("skip"))).Status);
            await service.CleanDayAsync(ana, new CleanDayRequest(true));
            Assert.Equal(UrgeStatus.Bought, (await service.DecideUrgeAsync(ana, buy.Id, new UrgeDecisionRequest("buy"))).Status);
            Assert.False((await service.GetTodayAsync(ana)).CleanDay);

            var points = await service.GetPointsAsync(ana);
            Assert.Equal(95, points.Total); // 10 + 10 + 50 yesterday, 25 for the skip; the bought day's clean-day award is gone

            // Circle.
            var invite = await service.CreateInviteAsync(ben);
            var ownerSeen = await service.RedeemInviteAsync(ana, invite.Code, null);
            Assert.Equal("Smoke Ben", ownerSeen.DisplayName);
            await Assert.ThrowsAsync<Penzy.Api.Errors.ApiException>(() => service.RedeemInviteAsync(ana, invite.Code, null));

            var board = await service.GetLeaderboardAsync(ben, "all");
            Assert.Equal(["Smoke Ana", "Smoke Ben"], board.Select(m => m.DisplayName));

            var feed = await service.GetFeedAsync(ben, 50);
            Assert.Contains(feed, f => f.Kind == Kinds.UrgeSkipped);
            Assert.Contains(feed, f => f.Kind == Kinds.Checkin);
            Assert.Contains(feed, f => f.Kind == Kinds.LevelComplete);
            Assert.DoesNotContain(feed, f => f.Kind == Kinds.LevelReopened);

            var profile = await service.GetProfileAsync(ben, me.Id);
            Assert.Equal(("$1,000 starter emergency fund", 0), (profile.LevelName, profile.HiddenConnections));

            await service.RemovePersonAsync(ben, me.Id);
            Assert.Single(await service.GetLeaderboardAsync(ben, "all"));
        }
        finally
        {
            await using var db = connections.Create();
            await db.OpenAsync();
            await db.ExecuteAsync(
                """
                DECLARE @ids TABLE (id UNIQUEIDENTIFIER);
                INSERT INTO @ids SELECT id FROM dbo.users WHERE external_id LIKE @pattern;
                DELETE FROM dbo.circle_links WHERE owner_id IN (SELECT id FROM @ids) OR viewer_id IN (SELECT id FROM @ids);
                DELETE FROM dbo.users WHERE id IN (SELECT id FROM @ids);
                """,
                new { pattern = $"smoke-test-{run}-%" });
        }
    }
}
