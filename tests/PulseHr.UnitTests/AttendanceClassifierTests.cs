using Microsoft.EntityFrameworkCore;
using PulseHr.Api.Services;
using PulseHr.Application.Attendance.Services;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;
// Disambiguate the entity from the enum of the same name in PulseHr.Domain.Enums.
using DomainLeaveType = PulseHr.Domain.Entities.LeaveType;
using PulseHr.Domain.Enums;

namespace PulseHr.UnitTests;

/// <summary>
/// Phase 15 verification: drives the AttendanceClassifierService end-to-end through
/// each of the 12 scenarios from the plan. Uses EF Core InMemory so we don't need
/// a SQL Server. Times below are written in Jordan local time and converted to UTC
/// (Jordan = UTC+3) when seeded into the DB.
/// </summary>
public class AttendanceClassifierTests : IDisposable
{
    private readonly PulseHrDbContext _db;
    private readonly AttendanceClassifierService _classifier;
    private readonly Guid _employeeId;
    private readonly Branch _branch;
    private readonly Department _dept;

    // Pulse Media (the user's test geofence) — matches their prod data.
    private const double BranchLat = 31.9752273;
    private const double BranchLng = 35.8438229;
    private const int BranchRadiusM = 100;

    private static readonly DateOnly TestDate = new(2026, 5, 6);
    private static readonly TimeOnly WorkStart = new(9, 0);
    private static readonly TimeOnly WorkEnd = new(17, 0);

    public AttendanceClassifierTests()
    {
        var opts = new DbContextOptionsBuilder<PulseHrDbContext>()
            .UseInMemoryDatabase($"phase15-tests-{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _db = new PulseHrDbContext(opts);
        _db.Database.EnsureCreated();

        _branch = new Branch
        {
            Id = Guid.NewGuid(),
            NameAr = "Pulse Media",
            NameEn = "Pulse Media",
            Latitude = (decimal)BranchLat,
            Longitude = (decimal)BranchLng,
            RadiusMeters = BranchRadiusM,
            IsActive = true,
        };
        _dept = new Department
        {
            Id = Guid.NewGuid(),
            NameAr = "اختبار",
            NameEn = "Test Dept",
            WorkStartTime = WorkStart,
            WorkEndTime = WorkEnd,
            WorkDays = 31,
        };
        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            EmployeeCode = "T001",
            FirstNameEn = "Test",
            LastNameEn = "Employee",
            FirstNameAr = "موظف",
            LastNameAr = "اختبار",
            BranchId = _branch.Id,
            Branch = _branch,
            DepartmentId = _dept.Id,
            Department = _dept,
            Status = EmployeeStatus.Active,
            HireDate = new DateOnly(2024, 1, 1),
        };
        var annualLt = new DomainLeaveType { Id = Guid.NewGuid(), Code = "ANNUAL", NameAr = "سنوية", NameEn = "Annual", IsPaid = true, MaxDays = 21 };
        var balance = new LeaveBalance
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            LeaveTypeId = annualLt.Id,
            LeaveType = annualLt,
            Year = TestDate.Year,
            EntitledHours = 168, // 21 days
            UsedHours = 0,
        };
        _db.Branches.Add(_branch);
        _db.Departments.Add(_dept);
        _db.Employees.Add(employee);
        _db.LeaveTypes.Add(annualLt);
        _db.LeaveBalances.Add(balance);
        _db.SaveChanges();
        _employeeId = employee.Id;

        _classifier = new AttendanceClassifierService(_db, new GeofenceService());
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>Returns a UTC DateTimeOffset for the given Jordan-local hour:minute on TestDate.</summary>
    private static DateTimeOffset Jt(int h, int m)
    {
        var jordan = new DateTimeOffset(TestDate.Year, TestDate.Month, TestDate.Day, h, m, 0, TimeSpan.FromHours(3));
        return jordan.ToUniversalTime();
    }

    private async Task<EarlyLeaveRequest> SeedApprovedLeaveAsync(TimeOnly start, TimeOnly end, EarlyLeaveKind kind = EarlyLeaveKind.Personal)
    {
        var leave = new EarlyLeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = _employeeId,
            Date = TestDate,
            StartTime = start,
            EndTime = end,
            Minutes = (end.Hour * 60 + end.Minute) - (start.Hour * 60 + start.Minute),
            Kind = kind,
            Status = EarlyLeaveStatus.Approved,
            HrApprovedAt = DateTimeOffset.UtcNow.AddDays(-1),
        };
        _db.EarlyLeaveRequests.Add(leave);
        // Personal also debits balance + creates a credit (matching ApplyApprovalEffectsAsync).
        if (kind == EarlyLeaveKind.Personal)
        {
            var bal = await _db.LeaveBalances.Include(b => b.LeaveType)
                .FirstAsync(b => b.EmployeeId == _employeeId && b.LeaveType!.Code == "ANNUAL" && b.Year == TestDate.Year);
            bal.UsedHours += leave.Minutes / 60m;
        }
        _db.AttendanceCredits.Add(new AttendanceCredit
        {
            EmployeeId = _employeeId,
            Date = TestDate,
            Minutes = leave.Minutes,
            Mode = kind == EarlyLeaveKind.Personal ? "leave" : "work",
        });
        await _db.SaveChangesAsync();
        return leave;
    }

    private Task<AttendanceClassifierService.ScanResult> Scan(int h, int m, double lat = BranchLat, double lng = BranchLng)
        => _classifier.ClassifyAndApplyAsync(_employeeId, lat, lng, _branch, deviceId: "TEST", ipAddress: null, Jt(h, m));

    private async Task<AttendanceMath.DayMissingBreakdown> ComputeMissingAsync()
    {
        var record = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == _employeeId && a.Date == TestDate);
        var leaves = await _db.EarlyLeaveRequests
            .Where(l => l.EmployeeId == _employeeId && l.Date == TestDate && l.Status == EarlyLeaveStatus.Approved)
            .ToListAsync();
        return AttendanceMath.Compute(record, leaves, WorkStart, WorkEnd);
    }

    public void Dispose() => _db.Dispose();

    // ─── Scenario 1: Plain day ───────────────────────────────────────────────

    [Fact]
    public async Task S1_PlainDay_NoLeave()
    {
        var r1 = await Scan(9, 2);
        var r2 = await Scan(17, 1);

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, r1.Outcome);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOut, r2.Outcome);

        var m = await ComputeMissingAsync();
        Assert.Equal(2, m.Late);          // 9:02 - 9:00
        Assert.Equal(0, m.Early);          // 17:01 vs 17:00 — left late, no penalty
        Assert.Equal(0, m.LeaveOverrun);
        Assert.Equal(2, m.Effective);
    }

    // ─── Scenario 2: Mid-day leave used exactly ──────────────────────────────

    [Fact]
    public async Task S2_MidDayLeave_OnTimeReturn()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn,    (await Scan(9, 0)).Outcome);
        var leaveOut = await Scan(13, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveOut,   leaveOut.Outcome);
        var leaveIn = await Scan(14, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveReturn, leaveIn.Outcome);
        Assert.Null(leaveIn.Extension);    // on-time return, no prompt
        Assert.Null(leaveIn.ShrinkApplied);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOut,   (await Scan(17, 0)).Outcome);

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 3: Leave covers WorkStart ──────────────────────────────────

    [Fact]
    public async Task S3_LeaveCoversWorkStart()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(9, 0), new TimeOnly(10, 0));

        var first = await Scan(10, 2);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckInAndLeaveReturn, first.Outcome);
        Assert.NotNull(first.Record);
        Assert.NotNull(first.Leave!.ActualInAt);
        Assert.Null(first.Leave.ActualOutAt);   // boundary leave — no out-scan happened

        Assert.Equal(AttendanceClassifierService.Outcome.CheckOut, (await Scan(17, 0)).Outcome);

        var m = await ComputeMissingAsync();
        Assert.Equal(2, m.Late);          // 10:02 vs effective_start = 10:00
        Assert.Equal(0, m.Early);
        Assert.Equal(0, m.LeaveOverrun);  // boundary leave doesn't overrun
        Assert.Equal(2, m.Effective);
    }

    // ─── Scenario 4: Leave covers WorkEnd ────────────────────────────────────

    [Fact]
    public async Task S4_LeaveCoversWorkEnd()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(16, 0), new TimeOnly(17, 0));

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, (await Scan(9, 0)).Outcome);
        var lastScan = await Scan(15, 58);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, lastScan.Outcome);
        Assert.NotNull(lastScan.Record!.CheckOutAt);
        Assert.NotNull(lastScan.Leave!.ActualOutAt);
        Assert.Null(lastScan.Leave.ActualInAt);  // boundary leave — no return scan

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Late);
        Assert.Equal(0, m.Early);          // CheckOutAt 15:58 vs effective_end 16:00 — within 5-min early window absorbs it
        Assert.Equal(0, m.LeaveOverrun);
        // The "5-min early-out window" guarantees no penalty when we close within it.
        // effective_end = 16:00, CheckOutAt = 15:58 → early = max(0, 16:00 - 15:58) = 2.
        // The plan says these 5 minutes don't count; AttendanceMath today doesn't enforce
        // that special case. The test asserts the spec — if it fails here, the math needs
        // to floor early to 0 when CheckOutAt is within EARLY_OUT_WINDOW_MIN of effective_end.
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 5: Both boundary leaves the same day ───────────────────────

    [Fact]
    public async Task S5_BothBoundaryLeaves()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(9, 0), new TimeOnly(10, 0));
        await SeedApprovedLeaveAsync(new TimeOnly(16, 0), new TimeOnly(17, 0));

        var s1 = await Scan(10, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckInAndLeaveReturn, s1.Outcome);
        var s2 = await Scan(16, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, s2.Outcome);

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Late);
        Assert.Equal(0, m.Early);
        Assert.Equal(0, m.LeaveOverrun);
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 6: Late return, accept extension flow ──────────────────────

    [Fact]
    public async Task S6_LateReturn_ExtensionPayloadEmitted()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn,  (await Scan(9, 0)).Outcome);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveOut, (await Scan(13, 0)).Outcome);

        var lateReturn = await Scan(14, 30);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveReturn, lateReturn.Outcome);
        Assert.NotNull(lateReturn.Extension);
        Assert.Equal(30, lateReturn.Extension!.ExtraMinutes);
        Assert.Equal("14:00", lateReturn.Extension.SuggestedStartTime);
        Assert.Equal("14:30", lateReturn.Extension.SuggestedEndTime);
    }

    // ─── Scenario 7: Late return, ignore extension → 30 min missing ──────────

    [Fact]
    public async Task S7_LateReturn_NoExtension_CountsAsMissing()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        await Scan(9, 0);
        await Scan(13, 0);
        await Scan(14, 30);                  // late return, extension declined (we don't submit a follow-up leave)
        await Scan(17, 0);

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Late);
        Assert.Equal(0, m.Early);
        Assert.Equal(30, m.LeaveOverrun);
        Assert.Equal(30, m.Effective);
    }

    // ─── Phase 17.3: late arrival from morning boundary, covered by extension ─

    [Fact]
    public async Task MorningBoundaryLate_WithExtensionLeave_NoLate()
    {
        // WorkStart = 09:00. Morning leave 09:00–09:30 covers WorkStart. Employee
        // arrives 09:54 (24 min after the leave ended). Extension leave 09:30–09:54
        // gets approved. The 24-min "late" period must be absorbed by the extension
        // — final Effective = 0.
        await SeedApprovedLeaveAsync(new TimeOnly(9, 0), new TimeOnly(9, 30));
        await SeedApprovedLeaveAsync(new TimeOnly(9, 30), new TimeOnly(9, 54));

        // First scan at 09:54 — triggers CheckInAndLeaveReturn against the morning
        // boundary leave with a 24-min late delta. The extension is already approved.
        await Scan(9, 54);
        await Scan(17, 0);   // normal checkout

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Late);          // extension covers the gap
        Assert.Equal(0, m.Early);
        Assert.Equal(0, m.LeaveOverrun);
        Assert.Equal(0, m.Effective);
    }

    // ─── Phase 17.2: late return with an approved extension leave → no overrun ─

    [Fact]
    public async Task LateReturn_WithApprovedExtensionLeave_NoOverrun()
    {
        // Original leave 13:00–14:00. User returns at 14:30, then a follow-up مغادرة
        // 14:00–14:30 is approved (the "extension"). The 30 min of late return are
        // covered by the extension and should NOT count as missing.
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));
        await SeedApprovedLeaveAsync(new TimeOnly(14, 0), new TimeOnly(14, 30));

        await Scan(9, 0);
        await Scan(13, 0);
        await Scan(14, 30);   // late return on the first leave
        await Scan(17, 0);

        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Late);
        Assert.Equal(0, m.Early);
        Assert.Equal(0, m.LeaveOverrun);   // covered by the second leave
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 8: Early return → silent shrink ────────────────────────────

    [Fact]
    public async Task S8_EarlyReturn_AutoShrink()
    {
        var leave = await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        await Scan(9, 0);
        await Scan(13, 0);
        var earlyReturn = await Scan(13, 30);

        Assert.Equal(AttendanceClassifierService.Outcome.LeaveReturn, earlyReturn.Outcome);
        Assert.NotNull(earlyReturn.ShrinkApplied);
        Assert.Equal("end", earlyReturn.ShrinkApplied!.Side);
        Assert.Equal("13:30", earlyReturn.ShrinkApplied.NewBoundary);
        Assert.Equal(30, earlyReturn.ShrinkApplied.MinutesRefunded);

        // Verify shrink persisted: leave is now 30 min, balance refunded by 30/60 = 0.5h
        var updated = await _db.EarlyLeaveRequests.FirstAsync(l => l.Id == leave.Id);
        Assert.Equal(new TimeOnly(13, 30), updated.EndTime);
        Assert.Equal(30, updated.Minutes);
        var newBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - 0.5m, newBalance);

        await Scan(17, 0);
        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 9: Unused leave (employee never scanned) ───────────────────

    [Fact]
    public async Task S9_UnusedLeave_NoPenalty()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        await Scan(9, 0);
        await Scan(17, 0);
        // No 13:00 / 14:00 scans — employee worked through the leave.

        var m = await ComputeMissingAsync();
        // Mid-day leave with no actual times → ActualInAt is null → no overrun.
        Assert.Equal(0, m.Effective);

        // The leave row is still Approved with NULL actuals (admin can mark-as-taken or cancel).
        var leave = await _db.EarlyLeaveRequests.FirstAsync();
        Assert.Equal(EarlyLeaveStatus.Approved, leave.Status);
        Assert.Null(leave.ActualOutAt);
        Assert.Null(leave.ActualInAt);
    }

    // ─── Scenario 10: 5-min early leave-out, no penalty ──────────────────────

    [Fact]
    public async Task S10_FiveMinEarlyLeaveOut_NoPenalty()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        await Scan(9, 0);
        var early = await Scan(12, 56);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveOut, early.Outcome);
        Assert.NotNull(early.Leave!.ActualOutAt);

        await Scan(14, 0);
        await Scan(17, 0);
        var m = await ComputeMissingAsync();
        Assert.Equal(0, m.Effective);
    }

    // ─── Scenario 11: Out-of-window early scan → REJECTED ─────────────────────
    // Phase 15.1: closing the day before WorkEnd − 5 min is no longer allowed
    // (the user must file a مغادرة to leave early). Used to fall through to
    // CHECK_OUT; now the classifier returns TooEarlyToCheckOut.

    [Fact]
    public async Task S11_OutOfWindowEarly_RejectsAsTooEarly()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        await Scan(9, 0);
        var tooEarly = await Scan(12, 30);
        Assert.Equal("TooEarlyToCheckOut", tooEarly.Error);

        // Day still open — no CheckOutAt was written.
        var record = await _db.AttendanceRecords.FirstAsync(a => a.EmployeeId == _employeeId);
        Assert.NotNull(record.CheckInAt);
        Assert.Null(record.CheckOutAt);
    }

    // ─── Scenario 12: Outside geofence → reject, token NOT consumed ──────────

    [Fact]
    public async Task S12_OutsideGeofence_Rejected()
    {
        // Scan from 1 km north of the branch (outside 100m radius)
        var farLat = BranchLat + 0.01;
        var r = await Scan(9, 0, farLat, BranchLng);
        Assert.Equal("OutsideGeofence", r.Error);

        // No record was written — employee can re-try after moving closer.
        var record = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == _employeeId);
        Assert.Null(record);
    }

    // ─── Bonus: scan exactly at StartTime — LEAVE_OUT, no shrink ─────────────

    [Fact]
    public async Task ExactStartTime_LeaveOut_NoShrink()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));

        await Scan(9, 0);
        var onTime = await Scan(13, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.LeaveOut, onTime.Outcome);
        Assert.Null(onTime.ShrinkApplied);  // delta = 0 → no shrink
    }

    // ─── Phase 15.5: late LEAVE_OUT silent shrink ────────────────────────────
    // Leave 11:00–13:00. Employee scans at 11:30 (30 min late). The leave should
    // shrink to 11:30–13:00, refunding 30 min to balance, with no client prompt.

    [Fact]
    public async Task LateOut_PastWindow_ShrinksLeaveStartTimeAndRefunds()
    {
        var leave = await SeedApprovedLeaveAsync(new TimeOnly(11, 0), new TimeOnly(13, 0));
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        await Scan(9, 0);
        var lateOut = await Scan(11, 30);

        Assert.Equal(AttendanceClassifierService.Outcome.LeaveOut, lateOut.Outcome);
        Assert.NotNull(lateOut.ShrinkApplied);
        Assert.Equal("start", lateOut.ShrinkApplied!.Side);
        Assert.Equal("11:30", lateOut.ShrinkApplied.NewBoundary);
        Assert.Equal(30, lateOut.ShrinkApplied.MinutesRefunded);

        var updated = await _db.EarlyLeaveRequests.FirstAsync(l => l.Id == leave.Id);
        Assert.Equal(new TimeOnly(11, 30), updated.StartTime);
        Assert.Equal(new TimeOnly(13, 0), updated.EndTime);
        Assert.Equal(90, updated.Minutes);

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - 0.5m, balanceAfter);
    }

    // ─── Bonus: REJECT after CheckOut ────────────────────────────────────────

    [Fact]
    public async Task RejectAfterCheckOut()
    {
        await Scan(9, 0);
        await Scan(17, 0);
        var afterClose = await Scan(17, 30);
        Assert.Equal("AlreadyCheckedOut", afterClose.Error);
    }

    // ─── Regression: morning boundary leave, employee returns mid-window ─────
    // Bug from prod (May 7): morning leave 08:30–09:30 covering WorkStart.
    // Employee arrived early at 09:22. The classifier only matched morning-leave
    // returns within ±2 min of EndTime, so 09:22 (8 min before) fell through to
    // plain CHECK_IN, leaving the leave unscanned. The user then had to
    // file a separate cancel/mark-taken to clean it up.
    //
    // Now: any first scan at or after the leave's StartTime, when the leave
    // covers WorkStart and hasn't been returned, fires CheckInAndLeaveReturn
    // with the existing reconciliation handling early/late.

    [Fact]
    public async Task MorningBoundaryLeave_EarlyReturn_FiresCheckInAndLeaveReturn_WithShrink()
    {
        // WorkStart = 09:00; we use a 09:00–10:00 leave so it covers WorkStart
        // (StartTime <= 09:00 < EndTime).
        var leave = await SeedApprovedLeaveAsync(new TimeOnly(9, 0), new TimeOnly(10, 0));
        var balanceBefore = (await _db.LeaveBalances.FirstAsync()).UsedHours;

        // Scan at 09:22 — 38 min before EndTime, well outside the ±2-min window.
        var first = await Scan(9, 22);

        Assert.Equal(AttendanceClassifierService.Outcome.CheckInAndLeaveReturn, first.Outcome);
        Assert.NotNull(first.Record);
        Assert.NotNull(first.Leave!.ActualInAt);
        Assert.Null(first.Leave.ActualOutAt); // boundary leave: no scan-out

        // Reconciliation: early return → silent shrink to 09:00–09:22.
        Assert.NotNull(first.ShrinkApplied);
        var updatedLeave = await _db.EarlyLeaveRequests.FirstAsync(l => l.Id == leave.Id);
        Assert.Equal(new TimeOnly(9, 22), updatedLeave.EndTime);
        Assert.Equal(22, updatedLeave.Minutes);

        // Balance refunded for the 38 unused minutes (38/60 hours).
        var balanceAfter = (await _db.LeaveBalances.FirstAsync()).UsedHours;
        Assert.Equal(balanceBefore - 38m / 60m, balanceAfter);

        // Closing the day still works through the gate.
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOut, (await Scan(17, 0)).Outcome);
    }

    // ─── Regression: evening boundary leave scanned past the 5-min window ────
    // Bug from prod: leave 15:00–17:00 (covers WorkEnd 17:00). User scanned at
    // 15:08 to start the leave. Old classifier returned "OnFullDayLeave"; the
    // exemption now lets it fire CHECK_OUT_AND_LEAVE_OUT regardless of how late
    // the scan is, as long as it's still inside the leave's window.

    [Fact]
    public async Task EveningBoundaryLeave_ScannedLate_FiresCheckOutAndLeaveOut()
    {
        await SeedApprovedLeaveAsync(new TimeOnly(15, 0), new TimeOnly(17, 0));
        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, (await Scan(9, 0)).Outcome);

        // 8 minutes past leave.StartTime — outside the standard ±5-min window.
        var lateBoundaryScan = await Scan(15, 8);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, lateBoundaryScan.Outcome);
        Assert.NotNull(lateBoundaryScan.Leave);
        Assert.NotNull(lateBoundaryScan.Leave!.ActualOutAt);
        Assert.NotNull(lateBoundaryScan.Record);
        Assert.NotNull(lateBoundaryScan.Record!.CheckOutAt);

        // Even much later inside the leave window should still be accepted.
        var record = await _db.AttendanceRecords.FirstAsync();
        record.CheckOutAt = null;       // reset for the second probe
        record.IsCheckOutWithinGeo = null;
        var leave = await _db.EarlyLeaveRequests.FirstAsync();
        leave.ActualOutAt = null;
        leave.ActualOutInRange = null;
        await _db.SaveChangesAsync();

        var muchLater = await Scan(16, 30);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, muchLater.Outcome);
    }

    // ─── Phase 15.7: boundary leave caps EndTime at WorkEnd + sets CheckOutAt to WorkEnd ─

    [Fact]
    public async Task BoundaryLeave_ScanInsideWindow_CheckOutAtIsWorkEndAndStartShrinks()
    {
        // Leave 16:00–17:00 covers WorkEnd 17:00.
        var leave = await SeedApprovedLeaveAsync(new TimeOnly(16, 0), new TimeOnly(17, 0));
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        await Scan(9, 0);

        var scan = await Scan(16, 7);  // 7 min into the leave window
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, scan.Outcome);

        var record = await _db.AttendanceRecords.FirstAsync();
        // CheckOutAt should reflect WorkEnd (17:00 Jordan), not the 16:07 scan time.
        var jordan = record.CheckOutAt!.Value.ToOffset(TimeSpan.FromHours(3));
        Assert.Equal(17, jordan.Hour);
        Assert.Equal(0, jordan.Minute);

        // Leave's ActualOutAt records the real scan time (audit trail).
        var jordanScan = scan.Leave!.ActualOutAt!.Value.ToOffset(TimeSpan.FromHours(3));
        Assert.Equal(16, jordanScan.Hour);
        Assert.Equal(7, jordanScan.Minute);

        // StartTime shrunk to scan time → leave is now 16:07–17:00 (53 min, refund 7).
        var updated = await _db.EarlyLeaveRequests.FirstAsync(l => l.Id == leave.Id);
        Assert.Equal(new TimeOnly(16, 7), updated.StartTime);
        Assert.Equal(new TimeOnly(17, 0), updated.EndTime);
        Assert.Equal(53, updated.Minutes);

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - (7m / 60m), balanceAfter);
    }

    [Fact]
    public async Task BoundaryLeave_EndPastWorkEnd_CapsLeaveAtWorkEndAndRefunds()
    {
        // Leave 16:00–17:30 — extends past WorkEnd 17:00. Should cap to 16:00–17:00.
        var leave = await SeedApprovedLeaveAsync(new TimeOnly(16, 0), new TimeOnly(17, 30));
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        await Scan(9, 0);
        var scan = await Scan(16, 0);
        Assert.Equal(AttendanceClassifierService.Outcome.CheckOutAndLeaveOut, scan.Outcome);

        var updated = await _db.EarlyLeaveRequests.FirstAsync(l => l.Id == leave.Id);
        Assert.Equal(new TimeOnly(16, 0), updated.StartTime);
        Assert.Equal(new TimeOnly(17, 0), updated.EndTime);   // capped at WorkEnd
        Assert.Equal(60, updated.Minutes);                     // 90 → 60

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - 0.5m, balanceAfter);     // 30 min refunded
    }

    // ─── Phase 17: auto-cancel today's annual LeaveRequest on check-in ───────

    private async Task<LeaveRequest> SeedAnnualLeaveAsync(DateOnly start, DateOnly end, LeaveStatus status, decimal days)
    {
        var annualLt = await _db.LeaveTypes.FirstAsync(t => t.Code == "ANNUAL");
        var leave = new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = _employeeId,
            LeaveTypeId = annualLt.Id,
            StartDate = start,
            EndDate = end,
            DaysRequested = days,
            Status = status,
        };
        _db.LeaveRequests.Add(leave);
        if (status == LeaveStatus.Approved)
        {
            var bal = await _db.LeaveBalances
                .FirstAsync(b => b.EmployeeId == _employeeId && b.LeaveTypeId == annualLt.Id && b.Year == start.Year);
            bal.UsedHours += days * 8m;
        }
        await _db.SaveChangesAsync();
        return leave;
    }

    [Fact]
    public async Task Phase17_TodayAnnualLeave_CancelledOnCheckIn()
    {
        // Approved single-day leave covering today only. Employee shows up anyway.
        var leave = await SeedAnnualLeaveAsync(TestDate, TestDate, LeaveStatus.Approved, 1m);
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        var scan = await Scan(9, 0);

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, scan.Outcome);
        Assert.NotNull(scan.AnnualLeaveCancelled);
        Assert.Equal("cancelled", scan.AnnualLeaveCancelled!.Kind);
        Assert.Equal(8m, scan.AnnualLeaveCancelled.RefundedHours);

        var updated = await _db.LeaveRequests.FirstAsync(r => r.Id == leave.Id);
        Assert.Equal(LeaveStatus.Cancelled, updated.Status);

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - 8m, balanceAfter);
    }

    [Fact]
    public async Task Phase17_MultiDayAnnualLeave_ShrunkToYesterday_OnCheckIn()
    {
        // Approved 5-day leave centered on TestDate. WorkDays mask = 31 (Sun–Thu).
        // TestDate = 2026-05-06 (Wed). Range: 2026-05-04 (Mon) .. 2026-05-08 (Fri).
        // Working days in full range: Mon, Tue, Wed, Thu = 4 (Fri excluded).
        // After shrink → past portion is Mon, Tue = 2 working days; refund = 4-2 = 2 days = 16h.
        var start = TestDate.AddDays(-2);
        var end = TestDate.AddDays(2);
        var leave = await SeedAnnualLeaveAsync(start, end, LeaveStatus.Approved, 4m);
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        var scan = await Scan(9, 0);

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, scan.Outcome);
        Assert.NotNull(scan.AnnualLeaveCancelled);
        Assert.Equal("shrunk", scan.AnnualLeaveCancelled!.Kind);
        Assert.Equal(16m, scan.AnnualLeaveCancelled.RefundedHours);

        var updated = await _db.LeaveRequests.FirstAsync(r => r.Id == leave.Id);
        Assert.Equal(LeaveStatus.Approved, updated.Status);
        Assert.Equal(TestDate.AddDays(-1), updated.EndDate);
        Assert.Equal(2m, updated.DaysRequested);

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance - 16m, balanceAfter);
    }

    [Fact]
    public async Task Phase17_PendingLeave_CancelledNoRefund_OnCheckIn()
    {
        // Pending leave — balance was never deducted. Cancel should not refund.
        var leave = await SeedAnnualLeaveAsync(TestDate, TestDate, LeaveStatus.PendingHr, 1m);
        var initialBalance = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;

        var scan = await Scan(9, 0);

        Assert.Equal(AttendanceClassifierService.Outcome.CheckIn, scan.Outcome);
        Assert.NotNull(scan.AnnualLeaveCancelled);
        Assert.Equal("cancelled", scan.AnnualLeaveCancelled!.Kind);
        Assert.Equal(0m, scan.AnnualLeaveCancelled.RefundedHours);

        var updated = await _db.LeaveRequests.FirstAsync(r => r.Id == leave.Id);
        Assert.Equal(LeaveStatus.Cancelled, updated.Status);

        var balanceAfter = (await _db.LeaveBalances.FirstAsync(b => b.EmployeeId == _employeeId)).UsedHours;
        Assert.Equal(initialBalance, balanceAfter);
    }
}
