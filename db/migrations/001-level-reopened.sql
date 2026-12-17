/* Adds the level_reopened point kind (going back to a finished level).
   For databases created from schema.sql before this change; schema.sql already has it.
   Run once, connected as a member of the SQL admin group, before deploying an API
   image that has POST /roadmap/levels/{level}/reopen. Safe to run twice. */

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'ck_pe_kind' AND parent_object_id = OBJECT_ID('dbo.point_events'))
    ALTER TABLE dbo.point_events DROP CONSTRAINT ck_pe_kind;

ALTER TABLE dbo.point_events ADD CONSTRAINT ck_pe_kind
    CHECK (kind IN ('checkin','clean_day','urge_skipped','goal_first','level_complete','level_reopened'));
GO
