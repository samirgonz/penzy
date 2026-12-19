using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Penzy.Api.Domain;

namespace Penzy.Api.Data;

/// <summary>Azure SQL, schema in db/schema.sql. Dates go over the wire as DATE, times as UTC DATETIME2.</summary>
public sealed class SqlPenzyStore(SqlConnectionFactory connections) : IPenzyStore
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    private static bool IsDuplicate(SqlException e) => e.Number is UniqueIndexViolation or UniqueConstraintViolation;

    private static DateTime ToSqlDate(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);
    private static DateOnly FromSqlDate(DateTime d) => DateOnly.FromDateTime(d);
    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
    private static DateTime? Utc(DateTime? d) => d is null ? null : Utc(d.Value);

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = connections.Create();
        await connection.OpenAsync();
        return connection;
    }

    // ---- users ------------------------------------------------------------------------

    private sealed record UserRow(Guid Id, string ExternalId, string DisplayName, string TimeZone)
    {
        public User ToUser() => new(Id, ExternalId, DisplayName, TimeZone);
    }

    private const string UserColumns = "id AS Id, external_id AS ExternalId, display_name AS DisplayName, time_zone AS TimeZone";

    public async Task<User?> FindUserByExternalIdAsync(string externalId)
    {
        await using var db = await OpenAsync();
        var row = await db.QuerySingleOrDefaultAsync<UserRow>(
            $"SELECT {UserColumns} FROM dbo.users WHERE external_id = @externalId", new { externalId });
        return row?.ToUser();
    }

    public async Task<User> CreateUserAsync(string externalId, string displayName, string timeZone, DateOnly today)
    {
        await using var db = await OpenAsync();
        await using var tx = (SqlTransaction)await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            var id = await db.QuerySingleAsync<Guid>(
                "INSERT INTO dbo.users (external_id, display_name, time_zone) OUTPUT inserted.id VALUES (@externalId, @displayName, @timeZone)",
                new { externalId, displayName, timeZone }, tx);
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.user_levels (user_id, level, status, started_on)
                SELECT @id, level, CASE WHEN level = 1 THEN 'active' ELSE 'upcoming' END,
                       CASE WHEN level = 1 THEN @today END
                FROM dbo.levels;
                INSERT INTO dbo.sharing_settings (user_id) VALUES (@id);
                """,
                new { id, today = ToSqlDate(today) }, tx);
            await tx.CommitAsync();
            return new User(id, externalId, displayName, timeZone);
        }
        catch (SqlException e) when (IsDuplicate(e))
        {
            // Another request created this user first.
            await tx.RollbackAsync();
            return await FindUserByExternalIdAsync(externalId)
                   ?? throw new InvalidOperationException("User vanished after a duplicate insert.", e);
        }
    }

    public async Task UpdateUserAsync(User user)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            "UPDATE dbo.users SET display_name = @DisplayName, time_zone = @TimeZone WHERE id = @Id", user);
    }

    public async Task<IReadOnlyList<User>> GetUsersAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0) return [];
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<UserRow>($"SELECT {UserColumns} FROM dbo.users WHERE id IN @ids", new { ids });
        return rows.Select(r => r.ToUser()).ToList();
    }

    // ---- sharing ----------------------------------------------------------------------

    public async Task<Sharing> GetSharingAsync(Guid userId)
    {
        await using var db = await OpenAsync();
        return await db.QuerySingleOrDefaultAsync<Sharing>(
                   "SELECT share_urges AS ShareUrges, share_goal_first AS ShareGoalFirst, share_checkins AS ShareCheckins FROM dbo.sharing_settings WHERE user_id = @userId",
                   new { userId })
               ?? Sharing.Default;
    }

    public async Task SaveSharingAsync(Guid userId, Sharing sharing)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            """
            MERGE dbo.sharing_settings WITH (HOLDLOCK) AS t
            USING (SELECT @userId AS user_id) AS s ON t.user_id = s.user_id
            WHEN MATCHED THEN UPDATE SET share_urges = @ShareUrges, share_goal_first = @ShareGoalFirst, share_checkins = @ShareCheckins
            WHEN NOT MATCHED THEN INSERT (user_id, share_urges, share_goal_first, share_checkins)
                                  VALUES (@userId, @ShareUrges, @ShareGoalFirst, @ShareCheckins);
            """,
            new { userId, sharing.ShareUrges, sharing.ShareGoalFirst, sharing.ShareCheckins });
    }

    // ---- levels -----------------------------------------------------------------------

    private sealed record LevelRow(
        int Level, string Name, string Status, int CompletionPoints, long? TargetCents, long? ProgressCents,
        bool MoneyDone, DateTime? StartedOn, DateTime? CompletedAt, string Payout)
    {
        public UserLevel ToLevel() => new(Level, Name, Status, CompletionPoints, TargetCents, ProgressCents, MoneyDone,
            StartedOn is null ? null : FromSqlDate(StartedOn.Value), Utc(CompletedAt), Payout);
    }

    public async Task<IReadOnlyList<UserLevel>> GetLevelsAsync(Guid userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<LevelRow>(
            """
            SELECT CAST(ul.level AS INT) AS Level, l.name AS Name, ul.status AS Status, l.completion_points AS CompletionPoints,
                   ul.target_cents AS TargetCents, ul.progress_cents AS ProgressCents, ul.money_done AS MoneyDone,
                   CAST(ul.started_on AS DATETIME2) AS StartedOn, ul.completed_at AS CompletedAt, ul.payout AS Payout
            FROM dbo.user_levels ul JOIN dbo.levels l ON l.level = ul.level
            WHERE ul.user_id = @userId
            ORDER BY ul.level
            """,
            new { userId });
        return rows.Select(r => r.ToLevel()).ToList();
    }

    public async Task SaveLevelAsync(Guid userId, UserLevel level)
    {
        await using var db = await OpenAsync();
        await UpdateLevelAsync(db, null, userId, level);
    }

    public async Task SaveLevelsAsync(Guid userId, IReadOnlyList<UserLevel> changed, PointEvent? pointEvent)
    {
        await using var db = await OpenAsync();
        await using var tx = (SqlTransaction)await db.BeginTransactionAsync();
        foreach (var level in changed)
            await UpdateLevelAsync(db, tx, userId, level);
        if (pointEvent is { } e)
        {
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.point_events (user_id, day, kind, base_points, multiplier, points, ref_id)
                VALUES (@UserId, @day, @Kind, @BasePoints, @Multiplier, @Points, @RefId)
                """,
                new { e.UserId, day = ToSqlDate(e.Day), e.Kind, e.BasePoints, e.Multiplier, e.Points, e.RefId },
                tx);
        }
        await tx.CommitAsync();
    }

    private static Task UpdateLevelAsync(SqlConnection db, SqlTransaction? tx, Guid userId, UserLevel level) =>
        db.ExecuteAsync(
            """
            UPDATE dbo.user_levels
            SET status = @Status, target_cents = @TargetCents, progress_cents = @ProgressCents, money_done = @MoneyDone,
                started_on = @StartedOn, completed_at = @CompletedAt, payout = @Payout
            WHERE user_id = @userId AND level = @Level
            """,
            new
            {
                userId, level.Level, level.Status, level.TargetCents, level.ProgressCents, level.MoneyDone,
                StartedOn = level.StartedOn is null ? (DateTime?)null : ToSqlDate(level.StartedOn.Value),
                level.CompletedAt, level.Payout,
            },
            tx);

    public async Task<IReadOnlyDictionary<Guid, int>> GetCurrentLevelsAsync(IReadOnlyCollection<Guid> userIds)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, int>();
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<(Guid UserId, int Level)>(
            """
            SELECT user_id, CAST(COALESCE(MIN(CASE WHEN status = 'active' THEN level END), MAX(level)) AS INT)
            FROM dbo.user_levels WHERE user_id IN @userIds GROUP BY user_id
            """,
            new { userIds });
        return rows.ToDictionary(r => r.UserId, r => r.Level);
    }

    // ---- days -------------------------------------------------------------------------

    private sealed record DayRow(DateTime Day, bool CheckedIn, bool? CleanDay, string? GoalFirst, bool FreezeUsed);

    public async Task<IReadOnlyDictionary<DateOnly, DayLog>> GetDayLogsAsync(Guid userId, DateOnly from, DateOnly to)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<DayRow>(
            """
            SELECT CAST(day AS DATETIME2) AS Day, checked_in AS CheckedIn, clean_day AS CleanDay, goal_first AS GoalFirst, freeze_used AS FreezeUsed
            FROM dbo.day_logs WHERE user_id = @userId AND day BETWEEN @from AND @to
            """,
            new { userId, from = ToSqlDate(from), to = ToSqlDate(to) });
        return rows.ToDictionary(
            r => FromSqlDate(r.Day),
            r => new DayLog(FromSqlDate(r.Day), r.CheckedIn, r.CleanDay, r.GoalFirst, r.FreezeUsed));
    }

    public async Task SaveDayLogAsync(Guid userId, DayLog log)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            """
            MERGE dbo.day_logs WITH (HOLDLOCK) AS t
            USING (SELECT @userId AS user_id, @day AS day) AS s ON t.user_id = s.user_id AND t.day = s.day
            WHEN MATCHED THEN UPDATE SET checked_in = @CheckedIn, clean_day = @CleanDay, goal_first = @GoalFirst, freeze_used = @FreezeUsed
            WHEN NOT MATCHED THEN INSERT (user_id, day, checked_in, clean_day, goal_first, freeze_used)
                                  VALUES (@userId, @day, @CheckedIn, @CleanDay, @GoalFirst, @FreezeUsed);
            """,
            new { userId, day = ToSqlDate(log.Day), log.CheckedIn, log.CleanDay, log.GoalFirst, log.FreezeUsed });
    }

    // ---- points -----------------------------------------------------------------------

    private sealed record EventRow(
        long Id, Guid UserId, DateTime Day, string Kind, int BasePoints, decimal Multiplier, int Points, Guid? RefId, DateTime CreatedAt)
    {
        public PointEvent ToEvent() => new(Id, UserId, FromSqlDate(Day), Kind, BasePoints, Multiplier, Points, RefId, Utc(CreatedAt));
    }

    public async Task<PointEvent?> FindDailyEventAsync(Guid userId, DateOnly day, string kind)
    {
        await using var db = await OpenAsync();
        var row = await db.QuerySingleOrDefaultAsync<EventRow>(
            """
            SELECT TOP (1) id AS Id, user_id AS UserId, CAST(day AS DATETIME2) AS Day, kind AS Kind, base_points AS BasePoints,
                   multiplier AS Multiplier, points AS Points, ref_id AS RefId, created_at AS CreatedAt
            FROM dbo.point_events WHERE user_id = @userId AND day = @day AND kind = @kind
            ORDER BY id
            """,
            new { userId, day = ToSqlDate(day), kind });
        return row?.ToEvent();
    }

    public async Task<bool> TryAddPointEventAsync(PointEvent e)
    {
        await using var db = await OpenAsync();
        try
        {
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.point_events (user_id, day, kind, base_points, multiplier, points, ref_id)
                VALUES (@UserId, @day, @Kind, @BasePoints, @Multiplier, @Points, @RefId)
                """,
                new { e.UserId, day = ToSqlDate(e.Day), e.Kind, e.BasePoints, e.Multiplier, e.Points, e.RefId });
            return true;
        }
        catch (SqlException ex) when (IsDuplicate(ex))
        {
            return false;
        }
    }

    public async Task DeletePointEventAsync(long id)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM dbo.point_events WHERE id = @id", new { id });
    }

    public async Task<int> SumPointsAsync(Guid userId, DateOnly? from = null, DateOnly? to = null)
    {
        await using var db = await OpenAsync();
        return await db.QuerySingleAsync<int>(
            """
            SELECT COALESCE(SUM(points), 0) FROM dbo.point_events
            WHERE user_id = @userId AND (@from IS NULL OR day >= @from) AND (@to IS NULL OR day <= @to)
            """,
            new
            {
                userId,
                from = from is null ? (DateTime?)null : ToSqlDate(from.Value),
                to = to is null ? (DateTime?)null : ToSqlDate(to.Value),
            });
    }

    public async Task<IReadOnlyDictionary<Guid, int>> SumPointsByUserAsync(IReadOnlyCollection<Guid> userIds, DateOnly? from)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, int>();
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<(Guid UserId, int Points)>(
            """
            SELECT user_id, COALESCE(SUM(points), 0) FROM dbo.point_events
            WHERE user_id IN @userIds AND (@from IS NULL OR day >= @from)
            GROUP BY user_id
            """,
            new { userIds, from = from is null ? (DateTime?)null : ToSqlDate(from.Value) });
        return rows.ToDictionary(r => r.UserId, r => r.Points);
    }

    // ---- urges ------------------------------------------------------------------------

    private const string UrgeColumns =
        "id AS Id, item AS Item, price_cents AS PriceCents, transcript AS Transcript, status AS Status, logged_at AS LoggedAt, decide_after AS DecideAfter, decided_at AS DecidedAt";

    private static Urge Normalize(Urge u) => u with { LoggedAt = Utc(u.LoggedAt), DecideAfter = Utc(u.DecideAfter), DecidedAt = Utc(u.DecidedAt) };

    public async Task<IReadOnlyList<Urge>> GetUrgesAsync(Guid userId, string? status)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<Urge>(
            $"SELECT {UrgeColumns} FROM dbo.urges WHERE user_id = @userId AND (@status IS NULL OR status = @status) ORDER BY logged_at DESC",
            new { userId, status });
        return rows.Select(Normalize).ToList();
    }

    public async Task<Urge?> GetUrgeAsync(Guid userId, Guid urgeId)
    {
        await using var db = await OpenAsync();
        var row = await db.QuerySingleOrDefaultAsync<Urge>(
            $"SELECT {UrgeColumns} FROM dbo.urges WHERE user_id = @userId AND id = @urgeId", new { userId, urgeId });
        return row is null ? null : Normalize(row);
    }

    public async Task AddUrgeAsync(Guid userId, Urge urge)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            """
            INSERT INTO dbo.urges (id, user_id, item, price_cents, transcript, status, logged_at, decide_after, decided_at)
            VALUES (@Id, @userId, @Item, @PriceCents, @Transcript, @Status, @LoggedAt, @DecideAfter, @DecidedAt)
            """,
            new { userId, urge.Id, urge.Item, urge.PriceCents, urge.Transcript, urge.Status, urge.LoggedAt, urge.DecideAfter, urge.DecidedAt });
    }

    public async Task UpdateUrgeAsync(Guid userId, Urge urge)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            "UPDATE dbo.urges SET status = @Status, decided_at = @DecidedAt WHERE user_id = @userId AND id = @Id",
            new { userId, urge.Id, urge.Status, urge.DecidedAt });
    }

    // ---- circle -----------------------------------------------------------------------

    public async Task<IReadOnlyList<Guid>> GetOwnersVisibleToAsync(Guid viewerId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<Guid>(
            "SELECT owner_id FROM dbo.circle_links WHERE viewer_id = @viewerId AND status = 'accepted'", new { viewerId });
        return rows.ToList();
    }

    public async Task<bool> CanSeeAsync(Guid viewerId, Guid ownerId)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.circle_links WHERE owner_id = @ownerId AND viewer_id = @viewerId AND status = 'accepted'",
            new { ownerId, viewerId }) > 0;
    }

    public async Task SaveAcceptedLinkAsync(Guid ownerId, Guid viewerId, DateTime nowUtc)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            """
            MERGE dbo.circle_links WITH (HOLDLOCK) AS t
            USING (SELECT @ownerId AS owner_id, @viewerId AS viewer_id) AS s
               ON t.owner_id = s.owner_id AND t.viewer_id = s.viewer_id
            WHEN MATCHED THEN UPDATE SET status = 'accepted', accepted_at = COALESCE(t.accepted_at, @nowUtc)
            WHEN NOT MATCHED THEN INSERT (owner_id, viewer_id, status, requested_at, accepted_at)
                                  VALUES (@ownerId, @viewerId, 'accepted', @nowUtc, @nowUtc);
            """,
            new { ownerId, viewerId, nowUtc });
    }

    public async Task RemoveLinksAsync(Guid userA, Guid userB)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            "DELETE FROM dbo.circle_links WHERE (owner_id = @userA AND viewer_id = @userB) OR (owner_id = @userB AND viewer_id = @userA)",
            new { userA, userB });
    }

    public async Task<IReadOnlyList<FeedEntry>> GetFeedAsync(Guid viewerId, int limit)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<FeedEntry>(
            """
            SELECT TOP (@limit) pe.user_id AS UserId, u.display_name AS DisplayName, pe.kind AS Kind, pe.points AS Points, pe.created_at AS At
            FROM dbo.point_events pe
            JOIN dbo.circle_links cl ON cl.owner_id = pe.user_id AND cl.viewer_id = @viewerId AND cl.status = 'accepted'
            JOIN dbo.users u ON u.id = pe.user_id
            LEFT JOIN dbo.sharing_settings s ON s.user_id = pe.user_id
            WHERE pe.kind IN ('clean_day', 'level_complete')
               OR (pe.kind = 'urge_skipped' AND COALESCE(s.share_urges, 1) = 1)
               OR (pe.kind = 'goal_first' AND COALESCE(s.share_goal_first, 1) = 1)
               OR (pe.kind = 'checkin' AND COALESCE(s.share_checkins, 0) = 1)
            ORDER BY pe.created_at DESC, pe.id DESC
            """,
            new { viewerId, limit });
        return rows.Select(r => r with { At = Utc(r.At) }).ToList();
    }

    // ---- invites ----------------------------------------------------------------------

    public async Task AddInviteAsync(Invite invite)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync(
            """
            INSERT INTO dbo.invites (code, owner_id, created_at, expires_at, max_uses, uses)
            VALUES (@Code, @OwnerId, @CreatedAt, @ExpiresAt, @MaxUses, @Uses)
            """,
            new { invite.Code, invite.OwnerId, invite.CreatedAt, invite.ExpiresAt, MaxUses = (byte)invite.MaxUses, Uses = (byte)invite.Uses });
    }

    private sealed record InviteRow(string Code, Guid OwnerId, DateTime CreatedAt, DateTime ExpiresAt, int MaxUses, int Uses);

    public async Task<Invite?> GetInviteAsync(string code)
    {
        await using var db = await OpenAsync();
        var row = await db.QuerySingleOrDefaultAsync<InviteRow>(
            """
            SELECT code AS Code, owner_id AS OwnerId, created_at AS CreatedAt, expires_at AS ExpiresAt,
                   CAST(max_uses AS INT) AS MaxUses, CAST(uses AS INT) AS Uses
            FROM dbo.invites WHERE code = @code
            """,
            new { code });
        return row is null ? null : new Invite(row.Code, row.OwnerId, Utc(row.CreatedAt), Utc(row.ExpiresAt), row.MaxUses, row.Uses);
    }

    public async Task<bool> TryUseInviteAsync(string code, DateTime nowUtc)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync(
            "UPDATE dbo.invites SET uses = uses + 1 WHERE code = @code AND uses < max_uses AND expires_at > @nowUtc",
            new { code, nowUtc }) == 1;
    }
}
