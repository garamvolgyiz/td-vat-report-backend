-- Bulk invoice template creator changes are API/service-only.
-- Generated templates are not persisted, and invoiceNumberPrefix is not stored.
-- Keep this script in migration order so deploys can record the no-schema step.
SELECT 1;
