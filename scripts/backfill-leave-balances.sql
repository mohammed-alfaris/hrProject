-- Backfill annual + all-other leave balances for 2026.
-- Idempotent: skips any (employee, leave_type) pair that already has a row.
-- Annual entitlement per Jordan Labour Law:
--   21 days if hired >= 5 years before 2026-01-01, else 14 days.
-- Other types use leave_types.MaxDays. Hours = days * 8.

DECLARE @TargetYear int = 2026;
DECLARE @YearStart  date = DATEFROMPARTS(@TargetYear, 1, 1);

-- 1) Preview: what WOULD be inserted (no writes).
SELECT
    e.EmployeeCode,
    e.FirstNameEn + ' ' + e.LastNameEn AS EmployeeName,
    lt.Code AS LeaveType,
    CASE WHEN lt.Code = 'ANNUAL'
         THEN CASE WHEN DATEDIFF(DAY, e.HireDate, @YearStart) / 365 >= 5 THEN 21 ELSE 14 END
         ELSE lt.MaxDays
    END AS Days,
    CASE WHEN lt.Code = 'ANNUAL'
         THEN CASE WHEN DATEDIFF(DAY, e.HireDate, @YearStart) / 365 >= 5 THEN 21 ELSE 14 END
         ELSE lt.MaxDays
    END * 8 AS Hours
FROM employees e
CROSS JOIN leave_types lt
WHERE e.Status = 0
  AND NOT EXISTS (
      SELECT 1 FROM leave_balances b
      WHERE b.EmployeeId  = e.Id
        AND b.LeaveTypeId = lt.Id
        AND b.Year        = @TargetYear
  )
ORDER BY e.EmployeeCode, lt.Code;

-- 2) Actual insert.
INSERT INTO leave_balances (Id, EmployeeId, LeaveTypeId, Year, EntitledHours, UsedHours, CarryOverHours)
SELECT
    NEWID(),
    e.Id,
    lt.Id,
    @TargetYear,
    CASE WHEN lt.Code = 'ANNUAL'
         THEN CASE WHEN DATEDIFF(DAY, e.HireDate, @YearStart) / 365 >= 5 THEN 21.0 ELSE 14.0 END
         ELSE CAST(lt.MaxDays AS decimal(9,4))
    END * 8,
    0,
    0
FROM employees e
CROSS JOIN leave_types lt
WHERE e.Status = 0
  AND NOT EXISTS (
      SELECT 1 FROM leave_balances b
      WHERE b.EmployeeId  = e.Id
        AND b.LeaveTypeId = lt.Id
        AND b.Year        = @TargetYear
  );

SELECT @@ROWCOUNT AS rows_inserted;
