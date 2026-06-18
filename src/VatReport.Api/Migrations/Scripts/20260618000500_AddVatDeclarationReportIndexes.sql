-- VAT declaration report APIs are read-only and reuse seller, invoice, invoice_line, and vat_rate.
-- These indexes support seller/date/direction filtering and VAT-level aggregation without report tables.
CREATE INDEX IF NOT EXISTS ix_invoice_seller_issue_date_direction
ON invoice (seller_id, issue_date, direction);

CREATE INDEX IF NOT EXISTS ix_invoice_line_invoice_vat_rate_percent
ON invoice_line (invoice_id, vat_rate_percent);
