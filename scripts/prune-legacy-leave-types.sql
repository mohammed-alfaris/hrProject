-- Prune legacy leave types (MARRIAGE, HAJJ, UNPAID) and any data referencing them.
-- Keeps: ANNUAL, SICK, PATERNITY, MATERNITY, BEREAVEMENT.
-- Idempotent — safe to re-run.

SET XACT_ABORT ON;
BEGIN TRAN;

-- 1) Preview what's about to go.
SELECT 'leave_balances'  AS table_name, COUNT(*) AS rows_to_remove
FROM leave_balances b
JOIN leave_types t ON t.Id = b.LeaveTypeId
WHERE t.Code IN ('MARRIAGE', 'HAJJ', 'UNPAID')
UNION ALL
SELECT 'leave_requests', COUNT(*)
FROM leave_requests r
JOIN leave_types t ON t.Id = r.LeaveTypeId
WHERE t.Code IN ('MARRIAGE', 'HAJJ', 'UNPAID')
UNION ALL
SELECT 'leave_types',    COUNT(*)
FROM leave_types
WHERE Code IN ('MARRIAGE', 'HAJJ', 'UNPAID');

-- 2) Delete requests + balances first (FK Restrict from leave_types).
DELETE FROM leave_requests
WHERE LeaveTypeId IN (SELECT Id FROM leave_types WHERE Code IN ('MARRIAGE', 'HAJJ', 'UNPAID'));

DELETE FROM leave_balances
WHERE LeaveTypeId IN (SELECT Id FROM leave_types WHERE Code IN ('MARRIAGE', 'HAJJ', 'UNPAID'));

-- 3) Then the leave types themselves.
DELETE FROM leave_types
WHERE Code IN ('MARRIAGE', 'HAJJ', 'UNPAID');

COMMIT;

-- 4) Verify.
SELECT Code, NameEn, NameAr, MaxDays, IsPaid
FROM leave_types
ORDER BY CASE Code
    WHEN 'ANNUAL'      THEN 0
    WHEN 'SICK'        THEN 1
    WHEN 'PATERNITY'   THEN 2
    WHEN 'MATERNITY'   THEN 3
    WHEN 'BEREAVEMENT' THEN 4
    ELSE 99
END;
