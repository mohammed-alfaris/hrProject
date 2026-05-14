-- Wipe ALL attendance + leave activity. Keeps employees, leave types,
-- and leave-balance ROWS (just resets the counters).
-- Idempotent — safe to re-run.

SET XACT_ABORT ON;
BEGIN TRAN;

-- 0) Preview counts before the wipe.
SELECT 'attendance_records'      AS table_name, COUNT(*) AS rows_before FROM attendance_records
UNION ALL SELECT 'attendance_credits',          COUNT(*) FROM attendance_credits
UNION ALL SELECT 'early_leave_requests',        COUNT(*) FROM early_leave_requests
UNION ALL SELECT 'leave_requests',              COUNT(*) FROM leave_requests
UNION ALL SELECT 'qr_attendance_tokens',        COUNT(*) FROM qr_attendance_tokens
UNION ALL SELECT 'leave_balances (rows kept)',  COUNT(*) FROM leave_balances;

-- 1) Activity tables — delete everything.
DELETE FROM attendance_records;
DELETE FROM attendance_credits;
DELETE FROM early_leave_requests;
DELETE FROM leave_requests;
DELETE FROM qr_attendance_tokens;

-- 2) Reset all balance counters so the year starts clean.
UPDATE leave_balances
SET UsedHours = 0,
    CarryOverHours = 0;

COMMIT;

-- 3) Verify zeros.
SELECT 'attendance_records'      AS table_name, COUNT(*) AS rows_after FROM attendance_records
UNION ALL SELECT 'attendance_credits',          COUNT(*) FROM attendance_credits
UNION ALL SELECT 'early_leave_requests',        COUNT(*) FROM early_leave_requests
UNION ALL SELECT 'leave_requests',              COUNT(*) FROM leave_requests
UNION ALL SELECT 'qr_attendance_tokens',        COUNT(*) FROM qr_attendance_tokens
UNION ALL SELECT 'leave_balances (UsedHours sum)',
                  CAST(ISNULL(SUM(UsedHours), 0) AS int) FROM leave_balances;
