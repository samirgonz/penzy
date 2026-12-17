using Penzy.Api.Data;
using Penzy.Api.Domain;

namespace Penzy.Api.Tests;

/// <summary>IPenzyStore in memory, with the same unique rules as db/schema.sql.</summary>
public sealed class InMemoryStore : IPenzyStore
{
    private static readonly string[] LevelNames =
        [
            "$1,000 starter emergency fund", "Pay off all debt except the house", "Full emergency fund, 3 to 6 months",
            "Invest 15% for retirement", "Save for children's college", "Pay off the home early", "Build wealth and give",
        ];
    private static readonly int[] CompletionPoints = [500, 1000, 2000, 4000, 8000, 16000, 32000]; // as seeded in db/schema.sql

    private readonly object _gate = new();
    private readonly List<User> _users = [];
    private readonly Dictionary<Guid, List<UserLevel>> _levels = [];
    private readonly Dictionary<(Guid, DateOnly), DayLog> _days = [];
    private readonly List<PointEvent> _events = [];
    private readonly Dictionary<Guid, List<Urge>> _urges = [];
    private readonly Dictionary<Guid, Sharing> _sharing = [];
    private readonly HashSet<(Guid Owner, Guid Viewer)> _links = [];
    private readonly Dictionary<string, Invite> _invites = [];
    private long _nextEventId = 1;

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public Task<User?> FindUserByExternalIdAsync(string externalId)
    {
        lock (_gate) return Task.FromResult(_users.SingleOrDefault(u => u.ExternalId == externalId));
    }

    public Task<User> CreateUserAsync(string externalId, string displayName, string timeZone, DateOnly today)
    {
        lock (_gate)
        {
            if (_users.SingleOrDefault(u => u.ExternalId == externalId) is { } existing) return Task.FromResult(existing);
            var user = new User(Guid.NewGuid(), externalId, displayName, timeZone);
            _users.Add(user);
            _levels[user.Id] = Enumerable.Range(1, 7).Select(n => new UserLevel(
                n, LevelNames[n - 1], n == 1 ? LevelStatus.Active : LevelStatus.Upcoming, CompletionPoints[n - 1],
                null, null, false, n == 1 ? today : null, null, Payout.None)).ToList();
            _sharing[user.Id] = Sharing.Default;
            return Task.FromResult(user);
        }
    }

    public Task UpdateUserAsync(User user)
    {
        lock (_gate) _users[_users.FindIndex(u => u.Id == user.Id)] = user;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<User>> GetUsersAsync(IReadOnlyCollection<Guid> ids)
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<User>>(_users.Where(u => ids.Contains(u.Id)).ToList());
    }

    public Task<Sharing> GetSharingAsync(Guid userId)
    {
        lock (_gate) return Task.FromResult(_sharing.GetValueOrDefault(userId) ?? Sharing.Default);
    }

    public Task SaveSharingAsync(Guid userId, Sharing sharing)
    {
        lock (_gate) _sharing[userId] = sharing;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<UserLevel>> GetLevelsAsync(Guid userId)
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<UserLevel>>(_levels[userId].ToList());
    }

    public Task SaveLevelAsync(Guid userId, UserLevel level)
    {
        lock (_gate)
        {
            var list = _levels[userId];
            list[list.FindIndex(l => l.Level == level.Level)] = level;
        }
        return Task.CompletedTask;
    }

    public Task SaveLevelsAsync(Guid userId, IReadOnlyList<UserLevel> changed, PointEvent? pointEvent)
    {
        lock (_gate)
        {
            foreach (var level in changed) SaveLevelAsync(userId, level);
            if (pointEvent is { } e) _events.Add(e with { Id = _nextEventId++, CreatedAt = Clock.GetUtcNow().UtcDateTime });
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<Guid, int>> GetCurrentLevelsAsync(IReadOnlyCollection<Guid> userIds)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, int>>(userIds.Where(_levels.ContainsKey).ToDictionary(
                id => id,
                id => _levels[id].FirstOrDefault(l => l.Status == LevelStatus.Active)?.Level ?? _levels[id].Max(l => l.Level)));
        }
    }

    public Task<IReadOnlyDictionary<DateOnly, DayLog>> GetDayLogsAsync(Guid userId, DateOnly from, DateOnly to)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyDictionary<DateOnly, DayLog>>(_days
                .Where(kv => kv.Key.Item1 == userId && kv.Key.Item2 >= from && kv.Key.Item2 <= to)
                .ToDictionary(kv => kv.Key.Item2, kv => kv.Value));
        }
    }

    public Task SaveDayLogAsync(Guid userId, DayLog log)
    {
        lock (_gate) _days[(userId, log.Day)] = log;
        return Task.CompletedTask;
    }

    /// <summary>Puts a day straight into the store, for setting up a streak.</summary>
    public void SeedDay(Guid userId, DayLog log) => SaveDayLogAsync(userId, log);

    public Task<PointEvent?> FindDailyEventAsync(Guid userId, DateOnly day, string kind)
    {
        lock (_gate) return Task.FromResult(_events.FirstOrDefault(e => e.UserId == userId && e.Day == day && e.Kind == kind));
    }

    public Task<bool> TryAddPointEventAsync(PointEvent e)
    {
        lock (_gate)
        {
            var daily = e.Kind is Kinds.Checkin or Kinds.CleanDay or Kinds.GoalFirst;
            if (daily && _events.Any(x => x.UserId == e.UserId && x.Day == e.Day && x.Kind == e.Kind)) return Task.FromResult(false);
            if (e.RefId is not null && _events.Any(x => x.RefId == e.RefId)) return Task.FromResult(false);
            _events.Add(e with { Id = _nextEventId++, CreatedAt = Clock.GetUtcNow().UtcDateTime });
            return Task.FromResult(true);
        }
    }

    public Task DeletePointEventAsync(long id)
    {
        lock (_gate) _events.RemoveAll(e => e.Id == id);
        return Task.CompletedTask;
    }

    public IReadOnlyList<PointEvent> Events
    {
        get { lock (_gate) return _events.ToList(); }
    }

    public Task<int> SumPointsAsync(Guid userId, DateOnly? from = null, DateOnly? to = null)
    {
        lock (_gate)
        {
            return Task.FromResult(_events
                .Where(e => e.UserId == userId && (from is null || e.Day >= from) && (to is null || e.Day <= to))
                .Sum(e => e.Points));
        }
    }

    public Task<IReadOnlyDictionary<Guid, int>> SumPointsByUserAsync(IReadOnlyCollection<Guid> userIds, DateOnly? from)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, int>>(_events
                .Where(e => userIds.Contains(e.UserId) && (from is null || e.Day >= from))
                .GroupBy(e => e.UserId)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Points)));
        }
    }

    public Task<IReadOnlyList<Urge>> GetUrgesAsync(Guid userId, string? status)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<Urge>>(_urges.GetValueOrDefault(userId, [])
                .Where(u => status is null || u.Status == status)
                .OrderByDescending(u => u.LoggedAt)
                .ToList());
        }
    }

    public Task<Urge?> GetUrgeAsync(Guid userId, Guid urgeId)
    {
        lock (_gate) return Task.FromResult(_urges.GetValueOrDefault(userId, []).SingleOrDefault(u => u.Id == urgeId));
    }

    public Task AddUrgeAsync(Guid userId, Urge urge)
    {
        lock (_gate)
        {
            if (!_urges.TryGetValue(userId, out var list)) _urges[userId] = list = [];
            list.Add(urge);
        }
        return Task.CompletedTask;
    }

    public Task UpdateUrgeAsync(Guid userId, Urge urge)
    {
        lock (_gate)
        {
            var list = _urges[userId];
            list[list.FindIndex(u => u.Id == urge.Id)] = urge;
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> GetOwnersVisibleToAsync(Guid viewerId)
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<Guid>>(_links.Where(l => l.Viewer == viewerId).Select(l => l.Owner).ToList());
    }

    public Task<bool> CanSeeAsync(Guid viewerId, Guid ownerId)
    {
        lock (_gate) return Task.FromResult(_links.Contains((ownerId, viewerId)));
    }

    public Task SaveAcceptedLinkAsync(Guid ownerId, Guid viewerId, DateTime nowUtc)
    {
        if (ownerId == viewerId) throw new InvalidOperationException("ck_cl_not_self");
        lock (_gate) _links.Add((ownerId, viewerId));
        return Task.CompletedTask;
    }

    public Task RemoveLinksAsync(Guid userA, Guid userB)
    {
        lock (_gate)
        {
            _links.Remove((userA, userB));
            _links.Remove((userB, userA));
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FeedEntry>> GetFeedAsync(Guid viewerId, int limit)
    {
        lock (_gate)
        {
            var feed = _events
                .Where(e => _links.Contains((e.UserId, viewerId)))
                .Where(e =>
                {
                    var s = _sharing.GetValueOrDefault(e.UserId) ?? Sharing.Default;
                    return e.Kind switch
                    {
                        Kinds.UrgeSkipped => s.ShareUrges,
                        Kinds.GoalFirst => s.ShareGoalFirst,
                        Kinds.Checkin => s.ShareCheckins,
                        Kinds.CleanDay or Kinds.LevelComplete => true,
                        _ => false, // level_reopened and anything new stay private
                    };
                })
                .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
                .Take(limit)
                .Select(e => new FeedEntry(e.UserId, _users.Single(u => u.Id == e.UserId).DisplayName, e.Kind, e.Points, e.CreatedAt))
                .ToList();
            return Task.FromResult<IReadOnlyList<FeedEntry>>(feed);
        }
    }

    public Task AddInviteAsync(Invite invite)
    {
        lock (_gate) _invites.Add(invite.Code, invite);
        return Task.CompletedTask;
    }

    public Task<Invite?> GetInviteAsync(string code)
    {
        lock (_gate) return Task.FromResult(_invites.GetValueOrDefault(code));
    }

    public Task<bool> TryUseInviteAsync(string code, DateTime nowUtc)
    {
        lock (_gate)
        {
            if (!_invites.TryGetValue(code, out var invite) || invite.Uses >= invite.MaxUses || invite.ExpiresAt <= nowUtc)
                return Task.FromResult(false);
            _invites[code] = invite with { Uses = invite.Uses + 1 };
            return Task.FromResult(true);
        }
    }
}
