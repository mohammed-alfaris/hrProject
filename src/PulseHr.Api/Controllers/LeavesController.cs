using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Middleware;
using PulseHr.Api.Resources;
using PulseHr.Application.Leaves.Services;
using PulseHr.Application.Notifications;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/leaves")]
[Authorize]
public class LeavesController(PulseHrDbContext db, LeaveBalanceService leaveSvc,
    INotificationService notify,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    /// <summary>
    /// Self-service: current user's own leave balance for the given year.
    /// Mobile app endpoint — derives EmployeeId from JWT.
    /// </summary>
    [HttpGet("balance/me")]
    public async Task<IActionResult> GetMyBalance([FromQuery] int? year)
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        return await GetBalance(employeeId.Value, year);
    }

    [HttpGet("balance/{employeeId:guid}")]
    public async Task<IActionResult> GetBalance(Guid employeeId, [FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var balances = await db.LeaveBalances
            .Include(b => b.LeaveType)
            .Where(b => b.EmployeeId == employeeId && b.Year == targetYear)
            .ToListAsync();

        return Ok(balances.Select(b => new
        {
            b.Id, b.LeaveTypeId, b.Year,
            // Hour-named (canonical, post-v2)
            b.EntitledHours, b.UsedHours, b.RemainingHours,
            // Day-named (back-compat — derived from hours, 1 day = 8 hours)
            b.EntitledDays, b.UsedDays, b.RemainingDays,
            LeaveType = b.LeaveType == null ? null : new
            {
                b.LeaveType.Code,
                name = LanguageExtensions.Localized(b.LeaveType.NameAr, b.LeaveType.NameEn),
                b.LeaveType.NameAr, b.LeaveType.NameEn,
                b.LeaveType.IsPaid
            }
        }));
    }

    [HttpGet("requests")]
    public async Task<IActionResult> ListRequests(
        [FromQuery] LeaveStatus? status,
        [FromQuery] Guid? employeeId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = db.LeaveRequests
            .Include(r => r.Employee)
            .Include(r => r.LeaveType)
            .AsQueryable();

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var role = User.FindFirstValue(ClaimTypes.Role);

        if (role == "Employee")
        {
            var user = await db.AppUsers.FindAsync(userId);
            if (user?.EmployeeId == null) return Forbid();
            query = query.Where(r => r.EmployeeId == user.EmployeeId.Value);
        }
        else if (employeeId.HasValue)
        {
            query = query.Where(r => r.EmployeeId == employeeId);
        }

        if (status.HasValue) query = query.Where(r => r.Status == status);

        var total = await query.CountAsync();
        var requests = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = requests.Select(r => new
        {
            r.Id, r.EmployeeId, r.StartDate, r.EndDate, r.DaysRequested,
            r.Reason, r.Status, r.CreatedAt, r.ApprovedAt, r.RejectionNote,
            r.ManagerId, r.ManagerApprovedAt, r.HrApprovedAt,
            employeeName = LanguageExtensions.Localized(
                $"{r.Employee?.FirstNameAr} {r.Employee?.LastNameAr}",
                $"{r.Employee?.FirstNameEn} {r.Employee?.LastNameEn}"),
            LeaveType = r.LeaveType == null ? null : new
            {
                r.LeaveType.Code,
                name = LanguageExtensions.Localized(r.LeaveType.NameAr, r.LeaveType.NameEn)
            }
        });

        return Ok(new { total, page, pageSize, items });
    }

    /// <summary>
    /// Submit a leave request. Two-step flow:
    ///   - If the requester has a direct manager → status = PendingManager.
    ///   - Otherwise (no manager) → status = PendingHr (skips manager step).
    ///   - SuperAdmin requests auto-approve (top of chain).
    /// </summary>
    [HttpPost("requests")]
    public async Task<IActionResult> SubmitRequest([FromBody] SubmitLeaveRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        var employeeId = user.EmployeeId.Value;

        if (req.EndDate < req.StartDate)
            return BadRequest(new { error = loc["EndDateBeforeStart"].Value });

        // Phase 16: reject overlap with any non-final leave on the same employee.
        // [a.Start, a.End] ∩ [req.Start, req.End] ≠ ∅ ⇔ a.Start <= req.End && req.Start <= a.End.
        var hasOverlap = await db.LeaveRequests.AnyAsync(r =>
            r.EmployeeId == employeeId
            && r.Status != LeaveStatus.Rejected
            && r.Status != LeaveStatus.Cancelled
            && r.StartDate <= req.EndDate
            && req.StartDate <= r.EndDate);
        if (hasOverlap)
            return BadRequest(new { error = loc["OverlappingLeave"].Value });

        var employee = await db.Employees
            .Include(e => e.Department)
            .FirstAsync(e => e.Id == employeeId);

        // Phase 16: compute working days, skipping weekends + public holidays.
        // Bitmask: Sun=1, Mon=2, Tue=4, Wed=8, Thu=16, Fri=32, Sat=64 (Jordan default 31 = Sun–Thu).
        var workDaysMask = employee.Department?.WorkDays ?? 31;
        var holidayDates = (await db.Holidays
            .Where(h => h.Date >= req.StartDate && h.Date <= req.EndDate
                     && (h.DepartmentId == null || h.DepartmentId == employee.DepartmentId))
            .Select(h => h.Date)
            .ToListAsync()).ToHashSet();

        decimal daysRequested = 0;
        for (var d = req.StartDate; d <= req.EndDate; d = d.AddDays(1))
        {
            var bit = 1 << (int)d.DayOfWeek;        // Sun=0 → bit 1, Mon=1 → bit 2, ...
            if ((workDaysMask & bit) == 0) continue; // weekend
            if (holidayDates.Contains(d)) continue;  // public holiday
            daysRequested++;
        }

        if (daysRequested <= 0)
            return BadRequest(new { error = loc["NoWorkingDaysInRange"].Value });

        var year = req.StartDate.Year;

        var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
            b.EmployeeId == employeeId && b.LeaveTypeId == req.LeaveTypeId && b.Year == year);

        if (balance == null || balance.RemainingHours < daysRequested * 8m)
            return BadRequest(new { error = loc["InsufficientLeaveBalance"].Value });

        var role = user.Role;
        var isTopOfChain = role == "SuperAdmin" || (role == "HRAdmin" && employee.ManagerId == null);

        // Status routing:
        //  - SuperAdmin: auto-approve (deduct balance now)
        //  - Has manager: PendingManager (waiting on supervisor)
        //  - No manager: PendingHr (skip-step, goes straight to HR/SuperAdmin)
        LeaveStatus status;
        if (isTopOfChain) status = LeaveStatus.Approved;
        else if (employee.ManagerId != null) status = LeaveStatus.PendingManager;
        else status = LeaveStatus.PendingHr;

        var leaveRequest = new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveTypeId = req.LeaveTypeId,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            DaysRequested = daysRequested,
            Reason = req.Reason,
            Status = status,
            ManagerId = employee.ManagerId,
            HrApprovedByUserId = isTopOfChain ? userId : null,
            HrApprovedAt = isTopOfChain ? DateTimeOffset.UtcNow : null,
            // Legacy single-step fields kept in sync for any old reader
            ApprovedBy = isTopOfChain ? userId : null,
            ApprovedAt = isTopOfChain ? DateTimeOffset.UtcNow : null,
        };

        if (isTopOfChain)
        {
            balance.UsedHours += daysRequested * 8m;
        }

        db.LeaveRequests.Add(leaveRequest);
        await db.SaveChangesAsync();

        // Notify the next approver
        if (status == LeaveStatus.PendingManager && employee.ManagerId != null)
        {
            var managerUserId = await db.AppUsers
                .Where(u => u.EmployeeId == employee.ManagerId)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync();
            if (managerUserId != null)
            {
                await notify.NotifyAsync(new NotificationPayload
                {
                    UserId = managerUserId,
                    Kind = NotificationKind.LeaveRequested,
                    TitleAr = "طلب إجازة جديد ينتظر موافقتك",
                    TitleEn = "A new leave request is awaiting your approval",
                    Url = "/leaves",
                });
            }
        }
        else if (status == LeaveStatus.PendingHr)
        {
            // Broadcast to SuperAdmins
            await notify.NotifyAsync(new NotificationPayload
            {
                Role = "SuperAdmin",
                Kind = NotificationKind.LeaveRequested,
                TitleAr = "طلب إجازة بانتظار موافقة الإدارة",
                TitleEn = "Leave request awaiting HR approval",
                Url = "/leaves",
            });
        }

        return Created($"/api/v1/leaves/requests/{leaveRequest.Id}", new { leaveRequest.Id, status = leaveRequest.Status.ToString() });
    }

    /// <summary>
    /// Approve a leave request. Branches on current status:
    ///   - PendingManager → only the snapshotted manager can approve → transitions to PendingHr.
    ///   - PendingHr → only SuperAdmin/HRAdmin can approve → transitions to Approved + balance deduction.
    /// </summary>
    [HttpPut("requests/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id)
    {
        var request = await db.LeaveRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = loc["LeaveRequestNotFound"].Value });

        var approverId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isHr = role == "SuperAdmin" || role == "HRAdmin";
        var myEmployeeId = await db.AppUsers
            .Where(u => u.Id == approverId)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();

        // Manager step
        if (request.Status == LeaveStatus.PendingManager)
        {
            if (myEmployeeId == null || request.ManagerId != myEmployeeId) return Forbid();
            request.Status = LeaveStatus.PendingHr;
            request.ManagerApprovedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();

            // Notify SuperAdmin queue
            await notify.NotifyAsync(new NotificationPayload
            {
                Role = "SuperAdmin",
                Kind = NotificationKind.LeaveRequested,
                TitleAr = "طلب إجازة بانتظار موافقة الإدارة",
                TitleEn = "Leave request awaiting HR approval",
                Url = "/leaves",
            });
            return NoContent();
        }

        // HR step
        if (request.Status == LeaveStatus.PendingHr || request.Status == LeaveStatus.Pending)
        {
            if (!isHr) return Forbid();

            var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
                b.EmployeeId == request.EmployeeId &&
                b.LeaveTypeId == request.LeaveTypeId &&
                b.Year == request.StartDate.Year);

            if (balance != null)
                balance.UsedHours += request.DaysRequested * 8m;

            request.Status = LeaveStatus.Approved;
            request.HrApprovedByUserId = approverId;
            request.HrApprovedAt = DateTimeOffset.UtcNow;
            request.ApprovedBy = approverId;
            request.ApprovedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();

            // Notify the requester
            var requesterUserId = await db.AppUsers
                .Where(u => u.EmployeeId == request.EmployeeId)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync();
            if (requesterUserId != null)
            {
                await notify.NotifyAsync(new NotificationPayload
                {
                    UserId = requesterUserId,
                    Kind = NotificationKind.LeaveApproved,
                    TitleAr = "تمت الموافقة على طلب إجازتك",
                    TitleEn = "Your leave request was approved",
                    Url = "/leaves",
                });
            }
            return NoContent();
        }

        return BadRequest(new { error = loc["LeaveRequestNotPending"].Value });
    }

    /// <summary>Reject a request at any pending stage (manager or HR).</summary>
    [HttpPut("requests/{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] RejectLeaveRequest req)
    {
        var request = await db.LeaveRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = loc["LeaveRequestNotFound"].Value });

        var approverId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isHr = role == "SuperAdmin" || role == "HRAdmin";
        var myEmployeeId = await db.AppUsers
            .Where(u => u.Id == approverId)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();

        // Authorization: caller must be the right person for the current stage
        if (request.Status == LeaveStatus.PendingManager)
        {
            if (myEmployeeId == null || request.ManagerId != myEmployeeId) return Forbid();
        }
        else if (request.Status == LeaveStatus.PendingHr || request.Status == LeaveStatus.Pending)
        {
            if (!isHr) return Forbid();
        }
        else
        {
            return BadRequest(new { error = loc["LeaveRequestNotPending"].Value });
        }

        request.Status = LeaveStatus.Rejected;
        request.RejectionNote = req.Note;
        request.RejectedByUserId = approverId;
        request.RejectedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        var requesterUserId = await db.AppUsers
            .Where(u => u.EmployeeId == request.EmployeeId)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync();
        if (requesterUserId != null)
        {
            await notify.NotifyAsync(new NotificationPayload
            {
                UserId = requesterUserId,
                Kind = NotificationKind.LeaveRejected,
                TitleAr = "تم رفض طلب إجازتك",
                TitleEn = "Your leave request was rejected",
                BodyAr = req.Note,
                BodyEn = req.Note,
                Url = "/leaves",
            });
        }
        return NoContent();
    }

    /// <summary>
    /// Active leave-type allowlist, in the order the pickers should render them.
    /// Codes not in this list (e.g. legacy MARRIAGE/HAJJ/UNPAID) are filtered out
    /// without a DB migration.
    /// </summary>
    private static readonly string[] ActiveLeaveTypeCodes =
    {
        "ANNUAL",       // 0 — primary
        "SICK",         // 1 — primary
        "PATERNITY",    // 2 — dad leave
        "MATERNITY",    // 3 — mom leave
        "BEREAVEMENT",  // 4 — death leave
    };

    [HttpGet("types")]
    public async Task<IActionResult> GetLeaveTypes()
    {
        var allowed = ActiveLeaveTypeCodes.ToHashSet();
        var types = await db.LeaveTypes
            .Where(t => allowed.Contains(t.Code))
            .ToListAsync();
        // Sort by the fixed display order above.
        var order = ActiveLeaveTypeCodes
            .Select((c, i) => (c, i))
            .ToDictionary(x => x.c, x => x.i);
        types = types.OrderBy(t => order[t.Code]).ToList();
        return Ok(types.Select(t => new
        {
            t.Id, t.Code,
            name = LanguageExtensions.Localized(t.NameAr, t.NameEn),
            t.NameAr, t.NameEn, t.IsPaid, t.MaxDays, t.HalfPayAfterDays
        }));
    }

    [HttpPost("balance/deduct/{employeeId:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> DeductBalance(Guid employeeId, [FromBody] DeductBalanceRequest req)
    {
        if (req.Days <= 0) return BadRequest(new { error = "DaysMustBePositive" });

        var employee = await db.Employees.FindAsync(employeeId);
        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var code = string.IsNullOrWhiteSpace(req.LeaveTypeCode) ? "ANNUAL" : req.LeaveTypeCode;
        var leaveType = await db.LeaveTypes.FirstOrDefaultAsync(l => l.Code == code);
        if (leaveType == null) return NotFound(new { error = "LeaveTypeNotFound" });

        var year = req.Year ?? DateTime.UtcNow.Year;
        var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
            b.EmployeeId == employeeId && b.LeaveTypeId == leaveType.Id && b.Year == year);

        if (balance == null)
        {
            var annualEntitlement = leaveSvc.GetAnnualEntitlement(employee.HireDate, year);
            var entitled = code == "ANNUAL" ? (decimal)annualEntitlement : (decimal)leaveType.MaxDays;
            balance = new LeaveBalance { EmployeeId = employeeId, LeaveTypeId = leaveType.Id, Year = year, EntitledHours = entitled * 8m, UsedHours = 0 };
            db.LeaveBalances.Add(balance);
        }

        if (balance.RemainingHours < req.Days * 8m)
            return BadRequest(new { error = "InsufficientBalance", remaining = balance.RemainingDays });

        balance.UsedHours += req.Days * 8m;

        // Optional: record an attendance credit so the monthly view can subtract these minutes
        if (req.AttendanceDate is { } credDate && req.AttendanceMinutes is { } credMin && credMin > 0)
        {
            db.AttendanceCredits.Add(new AttendanceCredit
            {
                EmployeeId = employeeId,
                Date = credDate,
                Minutes = credMin,
                Mode = "leave",
            });
        }

        await db.SaveChangesAsync();

        return Ok(new {
            balance.EntitledHours, balance.UsedHours, balance.RemainingHours,
            balance.EntitledDays, balance.UsedDays, balance.RemainingDays,
        });
    }

    [HttpPost("balance/initialize/{employeeId:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> InitializeBalance(Guid employeeId, [FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var employee = await db.Employees.FindAsync(employeeId);
        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var allowed = ActiveLeaveTypeCodes.ToHashSet();
        var leaveTypes = (await db.LeaveTypes.ToListAsync())
            .Where(t => allowed.Contains(t.Code))
            .ToList();
        var annualEntitlement = leaveSvc.GetAnnualEntitlement(employee.HireDate, targetYear);

        foreach (var lt in leaveTypes)
        {
            if (await db.LeaveBalances.AnyAsync(b =>
                b.EmployeeId == employeeId && b.LeaveTypeId == lt.Id && b.Year == targetYear))
                continue;

            var entitled = lt.Code switch
            {
                "ANNUAL" => (decimal)annualEntitlement,
                _ => (decimal)lt.MaxDays
            };

            db.LeaveBalances.Add(new LeaveBalance
            {
                EmployeeId = employeeId,
                LeaveTypeId = lt.Id,
                Year = targetYear,
                EntitledHours = entitled * 8m,
                UsedHours = 0
            });
        }

        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Backfill: walks every Active employee and creates missing balances for the
    /// target year. Idempotent — existing rows are untouched. Run once after
    /// deploying the auto-init Create endpoint to fix users imported before then.
    /// </summary>
    [HttpPost("balance/initialize-all")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> InitializeAll([FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var employees = await db.Employees
            .Where(e => e.Status == EmployeeStatus.Active)
            .ToListAsync();
        var allowed = ActiveLeaveTypeCodes.ToHashSet();
        var leaveTypes = (await db.LeaveTypes.ToListAsync())
            .Where(t => allowed.Contains(t.Code))
            .ToList();

        var existing = await db.LeaveBalances
            .Where(b => b.Year == targetYear)
            .Select(b => new { b.EmployeeId, b.LeaveTypeId })
            .ToListAsync();
        var have = new HashSet<(Guid, Guid)>(existing.Select(x => (x.EmployeeId, x.LeaveTypeId)));

        var inserted = 0;
        foreach (var emp in employees)
        {
            var annualEntitlement = leaveSvc.GetAnnualEntitlement(emp.HireDate, targetYear);
            foreach (var lt in leaveTypes)
            {
                if (have.Contains((emp.Id, lt.Id))) continue;
                var entitled = lt.Code switch
                {
                    "ANNUAL" => (decimal)annualEntitlement,
                    _ => (decimal)lt.MaxDays,
                };
                db.LeaveBalances.Add(new LeaveBalance
                {
                    EmployeeId = emp.Id,
                    LeaveTypeId = lt.Id,
                    Year = targetYear,
                    EntitledHours = entitled * 8m,
                    UsedHours = 0,
                });
                inserted++;
            }
        }
        if (inserted > 0) await db.SaveChangesAsync();
        return Ok(new { year = targetYear, employees = employees.Count, inserted });
    }
}

public record SubmitLeaveRequest(Guid LeaveTypeId, DateOnly StartDate, DateOnly EndDate, decimal DaysRequested, string? Reason);
public record RejectLeaveRequest(string? Note);
public record DeductBalanceRequest(decimal Days, int? Year, string? LeaveTypeCode, string? Reason,
    DateOnly? AttendanceDate, int? AttendanceMinutes);
