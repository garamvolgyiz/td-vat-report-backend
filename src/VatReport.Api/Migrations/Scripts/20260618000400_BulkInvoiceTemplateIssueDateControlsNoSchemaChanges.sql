-- Bulk invoice template issue date controls are API/service-only.
-- Generated templates are not persisted, and issueDate/issueDateFrom/issueDateTo are not stored.
-- Keep this script in migration order so deploys can record the no-schema step.
SELECT 1;
