using Penzy.Api.Domain;

namespace Penzy.Api.Data;

/// <summary>
/// Everything the API reads and writes. SqlPenzyStore is the real one; the tests use
/// an in-memory one, so the rules in PenzyService are tested without a database.
/// </summary>
public interface IPenzyStore
{
    // Users
    Task<User?> FindUserByExternalIdAsync(string externalId);

    /// <summary>Creates the user with level 1 active and the rest locked. Safe if two requests race.</summary>
    Task<User> CreateUserAsync(string externalId, string displayName, string timeZone, DateOnly today);

    Task UpdateUserAsync(User user);
    Task<IReadOnlyList<User>> GetUsersAsync(IReadOnlyCollection<Guid> ids);

    // Sharing
    Task<Sharing> GetSharingAsync(Guid userId);
    Task SaveSharingAsync(Guid userId, Sharing sharing);

    // Levels
    Task<IReadOnlyList<UserLevel>> GetLevelsAsync(Guid userId);
    Task SaveLevelAsync(Guid userId, UserLevel level);
    /// <summary>Saves the changed levels and their point event (completion or reopen) together, all or nothing.</summary>
    Task SaveLevelsAsync(Guid userId, IReadOnlyList<UserLevel> changed, PointEvent? pointEvent);

    /// <summary>Each user's active level, or 7 once all are done.</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetCurrentLevelsAsync(IReadOnlyCollection<Guid> userIds);

    // Days
    Task<IReadOnlyDictionary<DateOnly, DayLog>> GetDayLogsAsync(Guid userId, DateOnly from, DateOnly to);
    Task SaveDayLogAsync(Guid userId, DayLog log);

    // Points
    Task<PointEvent?> FindDailyEventAsync(Guid userId, DateOnly day, string kind);

    /// <summary>False when a unique index rejects it (already awarded).</summary>
    Task<bool> TryAddPointEventAsync(PointEvent pointEvent);

    Task DeletePointEventAsync(long id);
    Task<int> SumPointsAsync(Guid userId, DateOnly? from = null, DateOnly? to = null);
    Task<IReadOnlyDictionary<Guid, int>> SumPointsByUserAsync(IReadOnlyCollection<Guid> userIds, DateOnly? from);

    // Urges
    Task<IReadOnlyList<Urge>> GetUrgesAsync(Guid userId, string? status);
    Task<Urge?> GetUrgeAsync(Guid userId, Guid urgeId);
    Task AddUrgeAsync(Guid userId, Urge urge);
    Task UpdateUrgeAsync(Guid userId, Urge urge);

    // Circle: a link owner -> viewer lets the viewer see the owner.
    Task<IReadOnlyList<Guid>> GetOwnersVisibleToAsync(Guid viewerId);
    Task<bool> CanSeeAsync(Guid viewerId, Guid ownerId);
    Task SaveAcceptedLinkAsync(Guid ownerId, Guid viewerId, DateTime nowUtc);
    Task RemoveLinksAsync(Guid userA, Guid userB);

    /// <summary>Recent point events of people the viewer can see, filtered by their sharing settings.</summary>
    Task<IReadOnlyList<FeedEntry>> GetFeedAsync(Guid viewerId, int limit);

    // Invites
    Task AddInviteAsync(Invite invite);
    Task<Invite?> GetInviteAsync(string code);

    /// <summary>Counts one use if the code is unexpired and has uses left; false otherwise.</summary>
    Task<bool> TryUseInviteAsync(string code, DateTime nowUtc);
}
