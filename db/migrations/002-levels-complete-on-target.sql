/* Levels complete as soon as their money target is met, in any order, and each pays
   its completion points once. Renames status 'locked' to 'upcoming' and adds the
   payout column (none, paid, clawed). For databases created from schema.sql before
   this change; schema.sql already has it. Run once, after 001, connected as a member
   of the SQL admin group, before deploying the API image that needs it. */

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'ck_ul_status' AND parent_object_id = OBJECT_ID('dbo.user_levels'))
    ALTER TABLE dbo.user_levels DROP CONSTRAINT ck_ul_status;
GO

UPDATE dbo.user_levels SET status = 'upcoming' WHERE status = 'locked';
ALTER TABLE dbo.user_levels ADD CONSTRAINT ck_ul_status CHECK (status IN ('upcoming','active','done'));
GO

IF COL_LENGTH('dbo.user_levels', 'payout') IS NULL
    ALTER TABLE dbo.user_levels ADD payout VARCHAR(6) NOT NULL CONSTRAINT df_ul_payout DEFAULT 'none'
        CONSTRAINT ck_ul_payout CHECK (payout IN ('none','paid','clawed'));
GO

/* Levels finished before this change have had their completion points. */
UPDATE dbo.user_levels SET payout = 'paid' WHERE status = 'done' AND payout = 'none';
GO
