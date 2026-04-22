using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Api.Localization;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/departments")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class DepartmentsController(PulseHrDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var depts = await db.Departments
            .Include(d => d.JobTitles.OrderBy(j => j.Level))
                .ThenInclude(j => j.Employees)
            .Include(d => d.Employees)
            .OrderBy(d => d.NameEn)
            .ToListAsync();

        return Ok(depts.Select(d => MapDept(d)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var dept = await db.Departments
            .Include(d => d.JobTitles.OrderBy(j => j.Level))
                .ThenInclude(j => j.ReportsToJobTitle)
            .Include(d => d.Employees)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (dept == null) return NotFound();
        return Ok(MapDept(dept));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] DeptRequest req)
    {
        var dept = new Department
        {
            NameAr = req.NameAr,
            NameEn = req.NameEn,
            ManagerId = req.ManagerId,
            WorkDays = req.WorkDays ?? 31,
            WorkStartTime = req.WorkStartTime,
            WorkEndTime = req.WorkEndTime,
        };
        db.Departments.Add(dept);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = dept.Id }, MapDept(dept));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] DeptRequest req)
    {
        var dept = await db.Departments.FindAsync(id);
        if (dept == null) return NotFound();

        dept.NameAr = req.NameAr;
        dept.NameEn = req.NameEn;
        dept.ManagerId = req.ManagerId;
        dept.WorkDays = req.WorkDays ?? dept.WorkDays;
        dept.WorkStartTime = req.WorkStartTime;
        dept.WorkEndTime = req.WorkEndTime;

        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var dept = await db.Departments.Include(d => d.Employees).FirstOrDefaultAsync(d => d.Id == id);
        if (dept == null) return NotFound();
        if (dept.Employees.Count > 0)
            return Conflict(new { error = $"Cannot delete department with {dept.Employees.Count} active employees. Re-assign them first." });

        db.Departments.Remove(dept);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ── Job Titles ────────────────────────────────────────────────────────────

    [HttpGet("{id:guid}/job-titles")]
    public async Task<IActionResult> GetJobTitles(Guid id)
    {
        var titles = await db.JobTitles
            .Where(j => j.DepartmentId == id)
            .OrderBy(j => j.Level)
            .Select(j => new
            {
                j.Id, j.NameAr, j.NameEn, j.Level, j.ReportsToJobTitleId,
                name = LanguageExtensions.Localized(j.NameAr, j.NameEn),
                employeeCount = j.Employees.Count
            })
            .ToListAsync();

        return Ok(titles);
    }

    [HttpPost("{id:guid}/job-titles")]
    public async Task<IActionResult> AddJobTitle(Guid id, [FromBody] JobTitleRequest req)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == id))
            return NotFound();

        if (req.ReportsToJobTitleId.HasValue &&
            !await db.JobTitles.AnyAsync(j => j.Id == req.ReportsToJobTitleId && j.DepartmentId == id))
            return BadRequest(new { error = "ReportsTo job title must belong to the same department." });

        var jt = new JobTitle
        {
            DepartmentId = id,
            NameAr = req.NameAr,
            NameEn = req.NameEn,
            Level = req.Level,
            ReportsToJobTitleId = req.ReportsToJobTitleId,
        };
        db.JobTitles.Add(jt);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetJobTitles), new { id },
            new { jt.Id, jt.NameAr, jt.NameEn, jt.Level, jt.ReportsToJobTitleId,
                  name = LanguageExtensions.Localized(jt.NameAr, jt.NameEn), employeeCount = 0 });
    }

    [HttpPut("{id:guid}/job-titles/{jtId:guid}")]
    public async Task<IActionResult> UpdateJobTitle(Guid id, Guid jtId, [FromBody] JobTitleRequest req)
    {
        var jt = await db.JobTitles.FirstOrDefaultAsync(j => j.Id == jtId && j.DepartmentId == id);
        if (jt == null) return NotFound();

        if (req.ReportsToJobTitleId.HasValue && req.ReportsToJobTitleId == jtId)
            return BadRequest(new { error = "A job title cannot report to itself." });

        jt.NameAr = req.NameAr;
        jt.NameEn = req.NameEn;
        jt.Level = req.Level;
        jt.ReportsToJobTitleId = req.ReportsToJobTitleId;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}/job-titles/{jtId:guid}")]
    public async Task<IActionResult> DeleteJobTitle(Guid id, Guid jtId)
    {
        var jt = await db.JobTitles.Include(j => j.Employees).FirstOrDefaultAsync(j => j.Id == jtId && j.DepartmentId == id);
        if (jt == null) return NotFound();
        if (jt.Employees.Count > 0)
            return Conflict(new { error = $"Cannot delete job title assigned to {jt.Employees.Count} employee(s)." });

        // clear ReportsTo references to this title
        await db.JobTitles.Where(j => j.ReportsToJobTitleId == jtId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.ReportsToJobTitleId, (Guid?)null));

        db.JobTitles.Remove(jt);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static object MapDept(Department d) => new
    {
        d.Id,
        d.NameAr,
        d.NameEn,
        name = LanguageExtensions.Localized(d.NameAr, d.NameEn),
        d.ManagerId,
        d.WorkDays,
        workStartTime = d.WorkStartTime?.ToString("HH:mm"),
        workEndTime   = d.WorkEndTime?.ToString("HH:mm"),
        employeeCount = d.Employees.Count,
        jobTitles = d.JobTitles.OrderBy(j => j.Level).Select(j => new
        {
            j.Id, j.NameAr, j.NameEn, j.Level, j.ReportsToJobTitleId,
            name = LanguageExtensions.Localized(j.NameAr, j.NameEn),
            employeeCount = j.Employees.Count
        })
    };
}

public record DeptRequest(
    string NameAr,
    string NameEn,
    Guid? ManagerId,
    int? WorkDays,
    TimeOnly? WorkStartTime,
    TimeOnly? WorkEndTime);

public record JobTitleRequest(
    string NameAr,
    string NameEn,
    int Level,
    Guid? ReportsToJobTitleId);
