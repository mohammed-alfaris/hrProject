using Microsoft.EntityFrameworkCore;
using PulseHr.Application.Attendance.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Services;

/// <summary>
/// Phase 15: classifies a single QR/GPS scan as one of the seven outcomes and
/// applies the side-effects in a transactional way. Replaces the multi-segment
/// open-row branching in QrAttendanceController.Scan and AttendanceController.CheckIn.
///
/// Tolerance windows (Jordan local time):
/// - EARLY_OUT_WINDOW_MIN = 5  → scans 5 min before leave.StartTime classify as LEAVE_OUT
/// - LATE_OUT_WINDOW_MIN  = 5  → scans 5 min after leave.StartTime still classify as LEAVE_OUT
/// - RETURN_TOLERANCE_MIN = 2  → existing on-time return tolerance (early/late reconciliation)
/// </summary>
public class AttendanceClassifierService(PulseHrDbContext db, GeofenceService geo)
{
    public const int EARLY_OUT_WINDOW_MIN = 5;
    public const int LATE_OUT_WINDOW_MIN  = 5;
    public const int RETURN_TOLERANCE_MIN = 2;
    /// <summary>Deprecated post-Phase 17.1: regular CHECK_OUT now requires reaching
    /// WorkEnd exactly. The 5-min grace only applies to LEAVE_OUT scans. Kept at 0
    /// for any legacy external readers.</summary>
    public const int CHECK_OUT_BEFORE_WORKEND_MIN = 0;

    public enum Outcome
    {
        CheckIn,
        CheckInAndLeaveReturn,
        LeaveOut,
        LeaveReturn,
        CheckOutAndLeaveOut,
        CheckOut,
        RejectAlreadyClosed,
        RejectOnFullDayLeave,
        RejectNoShift,
    }

    /// <summary>Bundle returned to the controllers — matches the JSON response shape.</summary>
    public record ScanResult(
        Outcome Outcome,
        AttendanceRecord? Record,
        EarlyLeaveRequest? Leave,
        ExtensionInfo? Extension,
        ShrinkInfo? ShrinkApplied,
        string? Error,
        AnnualLeaveCancelledInfo? AnnualLeaveCancelled = null
    );

    public record ExtensionInfo(Guid SourceRequestId, int ExtraMinutes, string SuggestedStartTime, string SuggestedEndTime, string Kind);
    /// <summary>Reports that a leave's boundary moved silently (no client prompt).
    /// Side = "start" means leave.StartTime was pushed forward (late LEAVE_OUT scan);
    /// Side = "end"   means leave.EndTime was pulled back (early LEAVE_RETURN scan).</summary>
    public record ShrinkInfo(string Side, string NewBoundary, int MinutesRefunded);

    /// <summary>Phase 17: surfaced when an annual leave was auto-cancelled or shrunk on
    /// check-in because the employee showed up despite having an Approved/Pending leave
    /// covering today. Mobile shows a localized snackbar.</summary>
    public record AnnualLeaveCancelledInfo(string StartDate, string EndDate, decimal RefundedHours, string Kind);

    /// <summary>
    /// Classifies the scan, validates geofence (caller already validated the QR token if QR path),
    /// applies the appropriate writes, and returns the outcome + entities.
    /// Caller is responsible for: token validation, the surrounding HTTP transaction, mapping the
    /// ScanResult to JSON, and i18n on the error code.
    /// </summary>
    public async Task<ScanResult> ClassifyAndApplyAsync(
        Guid employeeId,
        double lat,
        double lng,
        Branch geofenceBranch,        // the kiosk's branch (QR path) or employee's branch (GPS path)
        string? deviceId,
        string? ipAddress,
        DateTimeOffset utcNow)
    {
        var jordan = utcNow.ToOffset(TimeSpan.FromHours(3));
        var today = DateOnly.FromDateTime(jordan.DateTime);
        var nowJordan = TimeOnly.FromTimeSpan(jordan.TimeOfDay);

        // Load employee + schedule. EmployeeShift overrides Department schedule when active.
        var employee = await db.Employees
            .Include(e => e.Department)
            .FirstAsync(e => e.Id == employeeId);
        var shift = await db.EmployeeShifts
            .Where(s => s.EmployeeId == employeeId && s.EffectiveFrom <= today && (s.EffectiveUntil == null || s.EffectiveUntil >= today))
            .OrderByDescending(s => s.EffectiveFrom)
            .FirstOrDefaultAsync();
        var workStart = shift?.WorkStartTime ?? employee.Department?.WorkStartTime;
        var workEnd   = shift?.WorkEndTime   ?? employee.Department?.WorkEndTime;
        if (workStart is null || workEnd is null)
            return new ScanResult(Outcome.RejectNoShift, null, null, null, null, "NoSchedule");

        // Geofence proof for this scan (always enforced — QR + GPS dual proof per Phase 15).
        var inRange = geo.IsWithinRadius(lat, lng,
            (double)geofenceBranch.Latitude, (double)geofenceBranch.Longitude,
            geofenceBranch.RadiusMeters);
        if (!inRange)
            return new ScanResult(Outcome.RejectNoShift, null, null, null, null, "OutsideGeofence");

        // Load today's record + approved leaves.
        var record = await db.AttendanceRecords
            .FirstOrDefaultAsync(a => a.EmployeeId == employeeId && a.Date == today);
        var leaves = await db.EarlyLeaveRequests
            .Where(l => l.EmployeeId == employeeId && l.Date == today && l.Status == EarlyLeaveStatus.Approved)
            .OrderBy(l => l.StartTime)
            .ToListAsync();

        // ─── 0. Reject if the user is scanning during a leave they've already taken
        // (both ActualOutAt and ActualInAt set). Otherwise mid-window scans during an
        // approved leave fall through to § 4, which will fire LEAVE_OUT with a silent
        // shrink (leave.StartTime moves forward to the scan time).
        var covering = leaves.FirstOrDefault(l => l.StartTime <= nowJordan && nowJordan < l.EndTime);
        if (covering is not null
            && covering.ActualOutAt is not null
            && covering.ActualInAt is not null)
        {
            return new ScanResult(Outcome.RejectOnFullDayLeave, record, covering, null, null, "OnFullDayLeave");
        }

        // ─── 1. Already on a leave (most specific) — this scan is the return.
        var activeLeave = leaves.FirstOrDefault(l => l.ActualOutAt is not null && l.ActualInAt is null);
        if (activeLeave is not null)
        {
            return await ApplyLeaveReturnAsync(activeLeave, utcNow, nowJordan, lat, lng, inRange, record);
        }

        // ─── 2. Day already closed.
        if (record?.CheckOutAt is not null)
            return new ScanResult(Outcome.RejectAlreadyClosed, record, null, null, null, "AlreadyCheckedOut");

        // ─── 3. First scan of the day.
        // A morning boundary leave (covers WorkStart) is "open" — there's no scan-out
        // because the leave begins before any work. Any first scan at or after the
        // leave's StartTime is the return-from-morning-leave event. Reconciliation
        // handles the three sub-cases:
        //   - now < EndTime − tolerance  → silent auto-shrink (early return)
        //   - now within ±tolerance      → on-time
        //   - now > EndTime + tolerance  → extension payload (late return)
        // We only match leaves that haven't already been returned (ActualInAt == null)
        // so a manually-marked leave doesn't double-fire.
        if (record is null || record.CheckInAt is null)
        {
            // Phase 17: any Approved/Pending annual leave covering today gets auto-handled
            // first. Cancels (or shrinks past-spanning ones), refunds balance. The result is
            // forwarded through the check-in path so the mobile can surface a notice.
            var annualCancelled = await MaybeCancelTodayAnnualLeaveAsync(employeeId, today, employee);

            var morningLeave = leaves.FirstOrDefault(l =>
                l.StartTime <= workStart!.Value && workStart!.Value < l.EndTime
                && l.ActualInAt is null);
            if (morningLeave is not null && morningLeave.StartTime <= nowJordan)
            {
                return await ApplyCheckInAndLeaveReturnAsync(
                    employee, geofenceBranch, morningLeave, utcNow, nowJordan,
                    lat, lng, inRange, deviceId, ipAddress, annualCancelled);
            }
            return await ApplyCheckInAsync(
                employee, geofenceBranch, utcNow, lat, lng, inRange, deviceId, ipAddress, annualCancelled);
        }

        // ─── 4. Day open — is an upcoming leave matching this scan?
        // A leave qualifies when nowJordan is in [StartTime − EARLY_OUT_WINDOW, EndTime).
        // - Within ±RETURN_TOLERANCE of StartTime  → on-time start, no shrink.
        // - Earlier (still inside EARLY_OUT_WINDOW) → silent early start (covered by leave).
        // - Later (anywhere up to EndTime)         → silent late start: leave.StartTime
        //   gets pushed forward to the scan time and the freed minutes are refunded.
        // Evening boundary leaves (covers WorkEnd) are subsumed by this single condition.
        var upcomingLeave = leaves
            .Where(l => l.ActualOutAt is null
                     && AddMinutes(l.StartTime, -EARLY_OUT_WINDOW_MIN) <= nowJordan
                     && nowJordan < l.EndTime)
            .OrderBy(l => l.StartTime)
            .FirstOrDefault();
        if (upcomingLeave is not null)
        {
            var coversWorkEnd = upcomingLeave.StartTime < workEnd!.Value
                             && workEnd!.Value <= upcomingLeave.EndTime;
            if (coversWorkEnd)
            {
                return await ApplyCheckOutAndLeaveOutAsync(record!, upcomingLeave, utcNow, nowJordan, today, workEnd!.Value, lat, lng, inRange);
            }
            return await ApplyLeaveOutAsync(upcomingLeave, utcNow, nowJordan, lat, lng, inRange, record);
        }

        // ─── 5. Open day, no leave context → check-out.
        // Phase 17.1: regular CHECK_OUT requires the clock to actually reach WorkEnd —
        // no 5-min slack. The slack only applies on the leave-out side (LEAVE_OUT_WINDOW
        // unchanged). Employees who want to leave early use a مغادرة request.
        if (nowJordan < workEnd!.Value)
        {
            return new ScanResult(Outcome.RejectAlreadyClosed, record, null, null, null, "TooEarlyToCheckOut");
        }
        return await ApplyCheckOutAsync(record!, utcNow, lat, lng, inRange);
    }

    // ─── Outcome appliers ────────────────────────────────────────────────────

    private async Task<ScanResult> ApplyCheckInAsync(
        Employee employee, Branch branch, DateTimeOffset now,
        double lat, double lng, bool inRange, string? deviceId, string? ipAddress,
        AnnualLeaveCancelledInfo? annualLeaveCancelled = null)
    {
        var record = new AttendanceRecord
        {
            EmployeeId = employee.Id,
            Date = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(3)).DateTime),
            CheckInAt = now,
            CheckInLat = (decimal)lat,
            CheckInLng = (decimal)lng,
            BranchId = branch.Id,
            IsWithinGeo = inRange,
            DeviceId = deviceId,
            IpAddress = ipAddress,
        };
        db.AttendanceRecords.Add(record);
        await db.SaveChangesAsync();
        return new ScanResult(Outcome.CheckIn, record, null, null, null, null, annualLeaveCancelled);
    }

    private async Task<ScanResult> ApplyCheckInAndLeaveReturnAsync(
        Employee employee, Branch branch, EarlyLeaveRequest leave,
        DateTimeOffset now, TimeOnly nowJordan,
        double lat, double lng, bool inRange, string? deviceId, string? ipAddress,
        AnnualLeaveCancelledInfo? annualLeaveCancelled = null)
    {
        var record = new AttendanceRecord
        {
            EmployeeId = employee.Id,
            Date = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(3)).DateTime),
            CheckInAt = now,
            CheckInLat = (decimal)lat,
            CheckInLng = (decimal)lng,
            BranchId = branch.Id,
            IsWithinGeo = inRange,
            DeviceId = deviceId,
            IpAddress = ipAddress,
        };
        db.AttendanceRecords.Add(record);

        leave.ActualInAt = now;
        leave.ActualInLat = (decimal)lat;
        leave.ActualInLng = (decimal)lng;
        leave.ActualInInRange = inRange;

        var (extension, shrink) = await ApplyReturnReconciliationAsync(leave, nowJordan);
        await db.SaveChangesAsync();
        return new ScanResult(Outcome.CheckInAndLeaveReturn, record, leave, extension, shrink, null, annualLeaveCancelled);
    }

    private async Task<ScanResult> ApplyLeaveOutAsync(
        EarlyLeaveRequest leave, DateTimeOffset now, TimeOnly nowJordan,
        double lat, double lng, bool inRange, AttendanceRecord? record)
    {
        leave.ActualOutAt = now;
        leave.ActualOutLat = (decimal)lat;
        leave.ActualOutLng = (decimal)lng;
        leave.ActualOutInRange = inRange;

        // If the scan is more than RETURN_TOLERANCE_MIN past the planned StartTime,
        // silently shrink the leave so it begins at scan time. Symmetric to the early-
        // return shrink on the LEAVE_RETURN side. Refunds the freed minutes (Personal).
        var shrink = await ApplyOutShrinkAsync(leave, nowJordan);

        await db.SaveChangesAsync();
        return new ScanResult(Outcome.LeaveOut, record, leave, null, shrink, null);
    }

    /// <summary>
    /// Phase 17: if the employee has an Approved or Pending annual leave (LeaveRequest)
    /// covering `today`, the act of checking in cancels or shrinks it and refunds the
    /// affected days. Behavior table:
    ///   - StartDate >= today  → full cancel; refund all DaysRequested * 8 hours if Approved.
    ///   - StartDate &lt; today  → shrink EndDate to today − 1, recompute DaysRequested via
    ///                            the same working-day count Phase 16 uses; refund the diff.
    ///   - Pending statuses    → cancel (no refund — balance wasn't deducted yet).
    /// </summary>
    private async Task<AnnualLeaveCancelledInfo?> MaybeCancelTodayAnnualLeaveAsync(
        Guid employeeId, DateOnly today, Employee employee)
    {
        var leave = await db.LeaveRequests
            .Include(r => r.LeaveType)
            .Where(r => r.EmployeeId == employeeId
                     && r.StartDate <= today && today <= r.EndDate
                     && (r.Status == LeaveStatus.Approved
                      || r.Status == LeaveStatus.PendingManager
                      || r.Status == LeaveStatus.PendingHr
                      || r.Status == LeaveStatus.Pending))
            .OrderBy(r => r.StartDate)
            .FirstOrDefaultAsync();
        if (leave is null) return null;

        var originalStart = leave.StartDate;
        var originalEnd = leave.EndDate;
        var originalDays = leave.DaysRequested;
        var wasApproved = leave.Status == LeaveStatus.Approved;
        decimal refundedHours;
        string kind;

        if (leave.StartDate >= today)
        {
            // Full cancel — entire leave is today or future.
            leave.Status = LeaveStatus.Cancelled;
            leave.RejectionNote = (leave.RejectionNote is null ? "" : leave.RejectionNote + " | ")
                                  + "Auto-cancelled on check-in";
            leave.RejectedAt = DateTimeOffset.UtcNow;
            refundedHours = wasApproved ? originalDays * 8m : 0m;
            kind = "cancelled";
        }
        else
        {
            // Shrink the leave to the past portion. Recompute working days for the
            // truncated range [StartDate, today-1] using the same rules as Phase 16.
            var newEnd = today.AddDays(-1);
            var workDaysMask = employee.Department?.WorkDays ?? 31;
            var holidayDates = (await db.Holidays
                .Where(h => h.Date >= leave.StartDate && h.Date <= newEnd
                         && (h.DepartmentId == null || h.DepartmentId == employee.DepartmentId))
                .Select(h => h.Date)
                .ToListAsync()).ToHashSet();
            decimal newDays = 0;
            for (var d = leave.StartDate; d <= newEnd; d = d.AddDays(1))
            {
                var bit = 1 << (int)d.DayOfWeek;
                if ((workDaysMask & bit) == 0) continue;
                if (holidayDates.Contains(d)) continue;
                newDays++;
            }

            if (newDays <= 0)
            {
                // No working days in the past portion — degrade to full cancel.
                leave.Status = LeaveStatus.Cancelled;
                leave.RejectionNote = (leave.RejectionNote is null ? "" : leave.RejectionNote + " | ")
                                      + "Auto-cancelled on check-in";
                leave.RejectedAt = DateTimeOffset.UtcNow;
                refundedHours = wasApproved ? originalDays * 8m : 0m;
                kind = "cancelled";
            }
            else
            {
                leave.EndDate = newEnd;
                leave.DaysRequested = newDays;
                refundedHours = wasApproved ? (originalDays - newDays) * 8m : 0m;
                kind = "shrunk";
            }
        }

        if (refundedHours > 0)
        {
            var year = originalStart.Year;
            var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
                b.EmployeeId == employeeId && b.LeaveTypeId == leave.LeaveTypeId && b.Year == year);
            if (balance is not null) balance.UsedHours -= refundedHours;
        }

        await db.SaveChangesAsync();

        return new AnnualLeaveCancelledInfo(
            originalStart.ToString("yyyy-MM-dd"),
            originalEnd.ToString("yyyy-MM-dd"),
            refundedHours,
            kind);
    }

    /// <summary>
    /// Late LEAVE_OUT reconciliation:
    /// - delta ≤ 0 (scan at or before StartTime, including the 5-min EARLY_OUT_WINDOW) → no-op.
    ///   The 5 min before are absorbed by the leave's coverage; the leave still begins at the
    ///   planned StartTime.
    /// - delta &gt; 0 → shrink leave.StartTime to nowJordan, recompute Minutes, refund balance
    ///   (Personal), adjust matching credit. No tolerance — even a 1-min late scan shrinks.
    /// </summary>
    private async Task<ShrinkInfo?> ApplyOutShrinkAsync(EarlyLeaveRequest leave, TimeOnly nowJordan)
    {
        var delta = SignedMinutes(nowJordan, leave.StartTime);  // positive when nowJordan is past StartTime
        if (delta <= 0) return null;

        var oldMinutes = leave.Minutes;
        var newMinutes = SignedMinutes(leave.EndTime, nowJordan);
        if (newMinutes <= 0 || newMinutes >= oldMinutes) return null;

        var refunded = oldMinutes - newMinutes;
        leave.StartTime = nowJordan;
        leave.Minutes = newMinutes;

        if (leave.Kind == EarlyLeaveKind.Personal)
        {
            var bal = await db.LeaveBalances.Include(b => b.LeaveType)
                .FirstOrDefaultAsync(b => b.EmployeeId == leave.EmployeeId
                                       && b.LeaveType!.Code == "ANNUAL"
                                       && b.Year == leave.Date.Year);
            if (bal is not null) bal.UsedHours -= refunded / 60m;
        }

        var mode = leave.Kind == EarlyLeaveKind.Personal ? "leave" : "work";
        var credit = await db.AttendanceCredits
            .Where(c => c.EmployeeId == leave.EmployeeId && c.Date == leave.Date && c.Mode == mode)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync();
        if (credit is not null) credit.Minutes = newMinutes;

        return new ShrinkInfo("start", nowJordan.ToString("HH:mm"), refunded);
    }

    private async Task<ScanResult> ApplyLeaveReturnAsync(
        EarlyLeaveRequest leave, DateTimeOffset now, TimeOnly nowJordan,
        double lat, double lng, bool inRange, AttendanceRecord? record)
    {
        leave.ActualInAt = now;
        leave.ActualInLat = (decimal)lat;
        leave.ActualInLng = (decimal)lng;
        leave.ActualInInRange = inRange;

        var (extension, shrink) = await ApplyReturnReconciliationAsync(leave, nowJordan);
        await db.SaveChangesAsync();
        return new ScanResult(Outcome.LeaveReturn, record, leave, extension, shrink, null);
    }

    private async Task<ScanResult> ApplyCheckOutAndLeaveOutAsync(
        AttendanceRecord record, EarlyLeaveRequest leave, DateTimeOffset now, TimeOnly nowJordan,
        DateOnly today, TimeOnly workEnd,
        double lat, double lng, bool inRange)
    {
        leave.ActualOutAt = now;
        leave.ActualOutLat = (decimal)lat;
        leave.ActualOutLng = (decimal)lng;
        leave.ActualOutInRange = inRange;

        // Cap the leave at WorkEnd if it extends past — there's no work after WorkEnd.
        if (leave.EndTime > workEnd) leave.EndTime = workEnd;

        // Shift StartTime forward to scan time if the user scanned past the planned start
        // (Phase 15.6 — same behavior as ApplyLeaveOutAsync on the non-boundary path).
        // Refund the freed minutes (StartTime delta + any EndTime cap delta combined).
        var oldMinutes = leave.Minutes;
        var newStart = nowJordan > leave.StartTime ? nowJordan : leave.StartTime;
        var newMinutes = SignedMinutes(leave.EndTime, newStart);
        if (newMinutes > 0 && newMinutes < oldMinutes)
        {
            var refunded = oldMinutes - newMinutes;
            leave.StartTime = newStart;
            leave.Minutes = newMinutes;

            if (leave.Kind == EarlyLeaveKind.Personal)
            {
                var bal = await db.LeaveBalances.Include(b => b.LeaveType)
                    .FirstOrDefaultAsync(b => b.EmployeeId == leave.EmployeeId
                                           && b.LeaveType!.Code == "ANNUAL"
                                           && b.Year == leave.Date.Year);
                if (bal is not null) bal.UsedHours -= refunded / 60m;
            }

            var mode = leave.Kind == EarlyLeaveKind.Personal ? "leave" : "work";
            var credit = await db.AttendanceCredits
                .Where(c => c.EmployeeId == leave.EmployeeId && c.Date == leave.Date && c.Mode == mode)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync();
            if (credit is not null) credit.Minutes = newMinutes;
        }

        // The user is on leave for the rest of the workday — record CheckOutAt at WorkEnd
        // (the day's effective end), not at the scan time. Keeps the day's recorded
        // duration consistent: scan at 16:05 with leave 16:00–17:00 reads as worked
        // 09:00 → 17:00 with a leave covering 16:00–17:00.
        var workEndAt = new DateTimeOffset(today.Year, today.Month, today.Day,
                                            workEnd.Hour, workEnd.Minute, 0, TimeSpan.FromHours(3));
        record.CheckOutAt = workEndAt;
        record.CheckOutLat = (decimal)lat;
        record.CheckOutLng = (decimal)lng;
        record.IsCheckOutWithinGeo = inRange;
        await db.SaveChangesAsync();
        return new ScanResult(Outcome.CheckOutAndLeaveOut, record, leave, null, null, null);
    }

    private async Task<ScanResult> ApplyCheckOutAsync(
        AttendanceRecord record, DateTimeOffset now,
        double lat, double lng, bool inRange)
    {
        record.CheckOutAt = now;
        record.CheckOutLat = (decimal)lat;
        record.CheckOutLng = (decimal)lng;
        record.IsCheckOutWithinGeo = inRange;
        await db.SaveChangesAsync();
        return new ScanResult(Outcome.CheckOut, record, null, null, null, null);
    }

    /// <summary>
    /// Smart مغادرة reconciliation on the LEAVE_RETURN side:
    ///   delta &lt; -tolerance → silent shrink + balance refund (Personal) + credit adjust
    ///   |delta| ≤ tolerance  → on-time, no-op
    ///   delta &gt; +tolerance  → return extension payload (mobile prompts user)
    /// Mirrors the previous AttendanceController/QrAttendanceController duplicated logic, now centralized.
    /// </summary>
    private async Task<(ExtensionInfo? extension, ShrinkInfo? shrink)> ApplyReturnReconciliationAsync(
        EarlyLeaveRequest leave, TimeOnly nowJordan)
    {
        var delta = SignedMinutes(nowJordan, leave.EndTime);

        if (delta < -RETURN_TOLERANCE_MIN)
        {
            // Early return — auto-shrink.
            var oldMinutes = leave.Minutes;
            var newMinutes = SignedMinutes(nowJordan, leave.StartTime);
            if (newMinutes <= 0 || newMinutes >= oldMinutes)
                return (null, null); // nothing to shrink (defensive)

            var refunded = oldMinutes - newMinutes;
            leave.EndTime = nowJordan;
            leave.Minutes = newMinutes;

            if (leave.Kind == EarlyLeaveKind.Personal)
            {
                var bal = await db.LeaveBalances.Include(b => b.LeaveType)
                    .FirstOrDefaultAsync(b => b.EmployeeId == leave.EmployeeId
                                           && b.LeaveType!.Code == "ANNUAL"
                                           && b.Year == leave.Date.Year);
                if (bal is not null) bal.UsedHours -= refunded / 60m;
            }
            // Adjust matching credit row.
            var mode = leave.Kind == EarlyLeaveKind.Personal ? "leave" : "work";
            var credit = await db.AttendanceCredits
                .Where(c => c.EmployeeId == leave.EmployeeId && c.Date == leave.Date && c.Mode == mode)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync();
            if (credit is not null) credit.Minutes = newMinutes;

            return (null, new ShrinkInfo("end", nowJordan.ToString("HH:mm"), refunded));
        }

        if (delta > RETURN_TOLERANCE_MIN)
        {
            // Late return — surface extension payload to the client.
            return (
                new ExtensionInfo(
                    leave.Id,
                    delta,
                    leave.EndTime.ToString("HH:mm"),
                    nowJordan.ToString("HH:mm"),
                    leave.Kind.ToString()),
                null
            );
        }

        return (null, null);  // on-time
    }

    // ─── Pure helpers ────────────────────────────────────────────────────────

    private static int SignedMinutes(TimeOnly later, TimeOnly earlier) =>
        (later.Hour * 60 + later.Minute) - (earlier.Hour * 60 + earlier.Minute);

    private static int AbsMinutes(TimeOnly a, TimeOnly b) =>
        Math.Abs(SignedMinutes(a, b));

    private static TimeOnly AddMinutes(TimeOnly t, int minutes)
    {
        var total = t.Hour * 60 + t.Minute + minutes;
        if (total < 0) total = 0;
        if (total > 1439) total = 1439;
        return new TimeOnly(total / 60, total % 60);
    }
}

/// <summary>
/// Pure read-side: derive late/early/leaveOverrun for a (record, leaves) pair
/// without touching the DB. Used by the admin list endpoint and the today-context endpoint.
/// </summary>
public static class AttendanceMath
{
    public record DayMissingBreakdown(int Late, int Early, int LeaveOverrun, int Effective);

    /// <summary>
    /// Computes the breakdown of missing minutes for a single day.
    /// Honors the boundary-leave rule: a leave covering WorkStart shifts effective_start to leave.EndTime,
    /// and a leave covering WorkEnd shifts effective_end to leave.StartTime. Mid-day leaves only contribute
    /// to LeaveOverrun (the late-return tail past EndTime + tolerance).
    /// </summary>
    public static DayMissingBreakdown Compute(
        AttendanceRecord? record,
        IEnumerable<EarlyLeaveRequest> approvedLeaves,
        TimeOnly? workStart,
        TimeOnly? workEnd)
    {
        if (record is null || record.CheckInAt is null || workStart is null || workEnd is null)
            return new(0, 0, 0, 0);

        // We compare in Jordan local time (the schedule is local).
        var checkInJ = record.CheckInAt.Value.ToOffset(TimeSpan.FromHours(3));
        var checkOutJ = record.CheckOutAt?.ToOffset(TimeSpan.FromHours(3));
        var checkInTime = TimeOnly.FromTimeSpan(checkInJ.TimeOfDay);
        var checkOutTime = checkOutJ.HasValue ? TimeOnly.FromTimeSpan(checkOutJ.Value.TimeOfDay) : (TimeOnly?)null;

        var leaves = approvedLeaves.OrderBy(l => l.StartTime).ToList();
        var morningLeave = leaves.FirstOrDefault(l => l.StartTime <= workStart.Value && workStart.Value < l.EndTime);
        var eveningLeave = leaves.FirstOrDefault(l => l.StartTime < workEnd.Value && workEnd.Value <= l.EndTime);

        var effectiveStart = morningLeave?.EndTime ?? workStart.Value;
        var effectiveEnd   = eveningLeave?.StartTime ?? workEnd.Value;

        var late  = Math.Max(0, Signed(checkInTime, effectiveStart));
        var early = checkOutTime.HasValue
            ? Math.Max(0, Signed(effectiveEnd, checkOutTime.Value))
            : 0;

        // Phase 17.3: any approved leave covering part of the late or early window
        // absorbs that overlap. Example: morning boundary leave 09:00–09:30 + extension
        // leave 09:30–09:54 + CheckIn at 09:54 → late was 24 min but the extension
        // covers all of it. Skip the boundary leave that already shifted effective_start
        // / effective_end so we don't double-count.
        if (late > 0)
        {
            late = Math.Max(0, late - CoverageMinutes(leaves, effectiveStart, checkInTime, exclude: morningLeave));
        }
        if (early > 0 && checkOutTime.HasValue)
        {
            early = Math.Max(0, early - CoverageMinutes(leaves, checkOutTime.Value, effectiveEnd, exclude: eveningLeave));
        }

        // Phase 15: 5-min early-out window applies to evening boundary leaves.
        // If we closed the day within 5 min of an evening leave's StartTime, the
        // small slack is absorbed (matches the policy: "5 min before don't count").
        if (eveningLeave is not null && early > 0 && early <= AttendanceClassifierService.EARLY_OUT_WINDOW_MIN)
            early = 0;

        var leaveOverrun = 0;
        foreach (var l in leaves)
        {
            if (l == morningLeave || l == eveningLeave) continue; // boundary leaves don't overrun
            if (l.ActualInAt is null) continue;                   // unused or never returned via scan
            var inJ = l.ActualInAt.Value.ToOffset(TimeSpan.FromHours(3));
            var inT = TimeOnly.FromTimeSpan(inJ.TimeOfDay);
            var over = Signed(inT, l.EndTime);
            if (over <= AttendanceClassifierService.RETURN_TOLERANCE_MIN) continue;

            // Phase 17.2: an extension leave covering [l.EndTime, ActualInAt] absorbs the overrun.
            var covered = CoverageMinutes(leaves, l.EndTime, inT, exclude: l);
            leaveOverrun += Math.Max(0, over - covered);
        }

        return new(late, early, leaveOverrun, late + early + leaveOverrun);
    }

    /// <summary>Total minutes inside [windowStart, windowEnd) covered by any leave in
    /// `pool` except `exclude`. Both `pool` and the window are in Jordan local time.</summary>
    private static int CoverageMinutes(
        IEnumerable<EarlyLeaveRequest> pool, TimeOnly windowStart, TimeOnly windowEnd,
        EarlyLeaveRequest? exclude)
    {
        var winStart = windowStart.Hour * 60 + windowStart.Minute;
        var winEnd   = windowEnd.Hour * 60 + windowEnd.Minute;
        if (winEnd <= winStart) return 0;
        var total = 0;
        foreach (var l in pool)
        {
            if (l == exclude) continue;
            var lStart = l.StartTime.Hour * 60 + l.StartTime.Minute;
            var lEnd   = l.EndTime.Hour * 60 + l.EndTime.Minute;
            total += Math.Max(0, Math.Min(lEnd, winEnd) - Math.Max(lStart, winStart));
        }
        return total;
    }

    private static int Signed(TimeOnly later, TimeOnly earlier) =>
        (later.Hour * 60 + later.Minute) - (earlier.Hour * 60 + earlier.Minute);
}
