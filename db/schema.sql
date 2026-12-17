/* Penzy MVP schema, Azure SQL (T-SQL).
   Rules this schema supports:
   - Points are for actions, never for amounts.
   - Dollar amounts (level progress, urge prices) are private to their owner and
     never leave the API through a circle endpoint.
   - A circle is one-way: owner_id lets viewer_id see owner_id's points, level and streak. */

CREATE TABLE dbo.users (
    id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_users PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    external_id   NVARCHAR(128)    NOT NULL CONSTRAINT uq_users_external UNIQUE, -- "oid"/"sub" claim from Entra External ID
    display_name  NVARCHAR(80)     NOT NULL,
    time_zone     NVARCHAR(64)     NOT NULL CONSTRAINT df_users_tz DEFAULT 'America/Vancouver', -- IANA name; decides what "today" is
    created_at    DATETIME2(0)     NOT NULL CONSTRAINT df_users_created DEFAULT SYSUTCDATETIME()
);

/* The seven levels (Dave Ramsey's baby steps). Reference data, same for everyone. */
CREATE TABLE dbo.levels (
    level             TINYINT       NOT NULL CONSTRAINT pk_levels PRIMARY KEY,
    name              NVARCHAR(80)  NOT NULL,
    completion_points INT           NOT NULL
);

INSERT INTO dbo.levels (level, name, completion_points) VALUES
 (1, N'$1,000 starter emergency fund',          500),
 (2, N'Pay off all debt except the house',      1000),
 (3, N'Full emergency fund, 3 to 6 months',     2000),
 (4, N'Invest 15% for retirement',              4000),
 (5, N'Save for children''s college',           8000),
 (6, N'Pay off the home early',                 16000),
 (7, N'Build wealth and give',                  32000);

/* Each user's position on the roadmap. progress_cents is private. */
CREATE TABLE dbo.user_levels (
    user_id         UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_ul_user REFERENCES dbo.users(id) ON DELETE CASCADE,
    level           TINYINT          NOT NULL CONSTRAINT fk_ul_level REFERENCES dbo.levels(level),
    status          VARCHAR(8)       NOT NULL CONSTRAINT ck_ul_status CHECK (status IN ('upcoming','active','done')),
    target_cents    BIGINT           NULL,     -- the user's own target, e.g. 100000 for level 1
    progress_cents  BIGINT           NULL,     -- private
    money_done      BIT              NOT NULL CONSTRAINT df_ul_money DEFAULT 0,
    started_on      DATE             NULL,
    completed_at    DATETIME2(0)     NULL,
    payout          VARCHAR(6)       NOT NULL CONSTRAINT df_ul_payout DEFAULT 'none'
                    CONSTRAINT ck_ul_payout CHECK (payout IN ('none','paid','clawed')),
    CONSTRAINT pk_user_levels PRIMARY KEY (user_id, level)
);
/* Level rules (enforced by the API):
   - A level is 'done' as soon as its money target is met (money_done = 1). Levels can
     be met in any order, so several can complete at once, e.g. at onboarding.
   - The lowest level that isn't done is 'active'; the others not done are 'upcoming'.
   - The first completion writes a 'level_complete' point event and sets payout = 'paid'.
   - If the target stops being met, the level reopens; when payout = 'paid' a
     'level_reopened' event takes the completion points back and payout = 'clawed'.
   - Completion points pay out once: a 'clawed' level that completes again earns nothing.
   - The streak doesn't gate levels; it only sets the multiplier on daily points. */

/* One row per user per local day. */
CREATE TABLE dbo.day_logs (
    user_id          UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_dl_user REFERENCES dbo.users(id) ON DELETE CASCADE,
    day              DATE             NOT NULL,      -- in the user's time zone
    checked_in       BIT              NOT NULL CONSTRAINT df_dl_checkin DEFAULT 0, -- "I wrote down today's spending"
    clean_day        BIT              NULL,          -- NULL = not answered; 0 once an urge is bought
    goal_first       VARCHAR(8)       NULL CONSTRAINT ck_dl_goal CHECK (goal_first IN ('moved','nothing')),
    freeze_used      BIT              NOT NULL CONSTRAINT df_dl_freeze DEFAULT 0, -- a missed day covered by the monthly freeze
    CONSTRAINT pk_day_logs PRIMARY KEY (user_id, day)
);

/* An urge logged by voice or text. price_cents and transcript are private. */
CREATE TABLE dbo.urges (
    id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_urges PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    user_id       UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_urges_user REFERENCES dbo.users(id) ON DELETE CASCADE,
    item          NVARCHAR(120)    NOT NULL,
    price_cents   BIGINT           NULL,
    transcript    NVARCHAR(500)    NULL,
    status        VARCHAR(9)       NOT NULL CONSTRAINT df_urges_status DEFAULT 'waiting'
                  CONSTRAINT ck_urges_status CHECK (status IN ('waiting','skipped','bought','cancelled')),
    logged_at     DATETIME2(0)     NOT NULL CONSTRAINT df_urges_logged DEFAULT SYSUTCDATETIME(),
    decide_after  DATETIME2(0)     NOT NULL,      -- logged_at + 24 hours
    decided_at    DATETIME2(0)     NULL
);
CREATE INDEX ix_urges_user_status ON dbo.urges (user_id, status, decide_after);

/* Ledger of every point earned or lost. The leaderboard sums this table.
   level_reopened is negative: a finished level whose money target stops being met
   loses its completion points (see the level rules above). */
CREATE TABLE dbo.point_events (
    id           BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT pk_point_events PRIMARY KEY,
    user_id      UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_pe_user REFERENCES dbo.users(id) ON DELETE CASCADE,
    day          DATE             NOT NULL,
    kind         VARCHAR(16)      NOT NULL CONSTRAINT ck_pe_kind
                 CHECK (kind IN ('checkin','clean_day','urge_skipped','goal_first','level_complete','level_reopened')),
    base_points  INT              NOT NULL,     -- 10, 10, 25, 50, or +/- the level's completion_points
    multiplier   DECIMAL(3,2)     NOT NULL,     -- 1.00, 1.50 (7-day streak) or 2.00 (30-day streak)
    points       INT              NOT NULL,     -- base_points * multiplier, rounded; negative for level_reopened
    ref_id       UNIQUEIDENTIFIER NULL,         -- the urge, for urge_skipped
    created_at   DATETIME2(0)     NOT NULL CONSTRAINT df_pe_created DEFAULT SYSUTCDATETIME()
);
-- At most one check-in, clean day and goal-first award per user per day.
CREATE UNIQUE INDEX ux_pe_daily ON dbo.point_events (user_id, day, kind)
    WHERE kind IN ('checkin','clean_day','goal_first');
-- An urge can only be rewarded once.
CREATE UNIQUE INDEX ux_pe_urge ON dbo.point_events (ref_id) WHERE ref_id IS NOT NULL;
CREATE INDEX ix_pe_user_day ON dbo.point_events (user_id, day) INCLUDE (points);

/* What a user shows in the circle feed. Points, level and streak are always shared. */
CREATE TABLE dbo.sharing_settings (
    user_id          UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_sharing PRIMARY KEY
                     CONSTRAINT fk_sharing_user REFERENCES dbo.users(id) ON DELETE CASCADE,
    share_urges      BIT NOT NULL CONSTRAINT df_sh_urges   DEFAULT 1,
    share_goal_first BIT NOT NULL CONSTRAINT df_sh_goal    DEFAULT 1,
    share_checkins   BIT NOT NULL CONSTRAINT df_sh_checkin DEFAULT 0
);

/* One-way visibility: viewer_id can see owner_id once owner_id has accepted. */
CREATE TABLE dbo.circle_links (
    owner_id     UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_cl_owner  REFERENCES dbo.users(id),
    viewer_id    UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_cl_viewer REFERENCES dbo.users(id),
    status       VARCHAR(8)       NOT NULL CONSTRAINT ck_cl_status CHECK (status IN ('pending','accepted')),
    requested_at DATETIME2(0)     NOT NULL CONSTRAINT df_cl_req DEFAULT SYSUTCDATETIME(),
    accepted_at  DATETIME2(0)     NULL,
    CONSTRAINT pk_circle_links PRIMARY KEY (owner_id, viewer_id),
    CONSTRAINT ck_cl_not_self CHECK (owner_id <> viewer_id)
);
CREATE INDEX ix_cl_viewer ON dbo.circle_links (viewer_id, status) INCLUDE (owner_id);
/* Deleting a user: delete their circle_links rows first (no cascade here, because
   SQL Server refuses two cascade paths into one table). */

/* Invite codes. Redeeming one creates an accepted link owner -> redeemer. */
CREATE TABLE dbo.invites (
    code        CHAR(10)         NOT NULL CONSTRAINT pk_invites PRIMARY KEY,
    owner_id    UNIQUEIDENTIFIER NOT NULL CONSTRAINT fk_inv_owner REFERENCES dbo.users(id) ON DELETE CASCADE,
    created_at  DATETIME2(0)     NOT NULL CONSTRAINT df_inv_created DEFAULT SYSUTCDATETIME(),
    expires_at  DATETIME2(0)     NOT NULL,
    max_uses    TINYINT          NOT NULL CONSTRAINT df_inv_max DEFAULT 1,
    uses        TINYINT          NOT NULL CONSTRAINT df_inv_uses DEFAULT 0
);
GO

/* Monthly point totals. The API joins this to circle_links (accepted, viewer = me)
   plus my own row to build the leaderboard. Only points and levels leave the API. */
CREATE OR ALTER VIEW dbo.v_month_points AS
SELECT user_id,
       DATEFROMPARTS(YEAR(day), MONTH(day), 1) AS month_start,
       SUM(points) AS points
FROM dbo.point_events
GROUP BY user_id, DATEFROMPARTS(YEAR(day), MONTH(day), 1);
GO
