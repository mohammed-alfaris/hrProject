using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Employee paperwork — contracts, NID copies, certificates, etc.
/// Files are written under <c>App_Data/employee-documents/{employeeId}/{guid}{ext}</c>
/// (path is never user-supplied).
/// </summary>
[ApiController]
[Route("api/v1/employees/{employeeId:guid}/documents")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class EmployeeDocumentsController(PulseHrDbContext db, IWebHostEnvironment env) : ControllerBase
{
    private const long MaxFileSize = 10 * 1024 * 1024;        // 10 MB
    private static readonly string[] AllowedContentTypes =
    {
        "application/pdf",
        "image/jpeg", "image/png", "image/webp",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    private string Root => Path.Combine(env.ContentRootPath, "App_Data", "employee-documents");

    [HttpGet]
    public async Task<IActionResult> List(Guid employeeId)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId)) return NotFound();
        var docs = await db.EmployeeDocuments
            .AsNoTracking()
            .Where(d => d.EmployeeId == employeeId)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new
            {
                d.Id, d.Type, d.FileName, d.ContentType, d.SizeBytes,
                d.Description, d.ExpiresOn, d.UploadedAt
            })
            .ToListAsync();
        return Ok(docs);
    }

    [HttpPost]
    [RequestSizeLimit(MaxFileSize)]
    public async Task<IActionResult> Upload(
        Guid employeeId,
        IFormFile file,
        [FromForm] EmployeeDocumentType type = EmployeeDocumentType.Other,
        [FromForm] string? description = null,
        [FromForm] DateOnly? expiresOn = null)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId)) return NotFound();
        if (file == null || file.Length == 0) return BadRequest(new { error = "EmptyFile" });
        if (file.Length > MaxFileSize) return BadRequest(new { error = "FileTooLarge" });
        if (!AllowedContentTypes.Contains(file.ContentType)) return BadRequest(new { error = "UnsupportedType" });

        var safeName = Path.GetFileName(file.FileName);   // strip any path components
        var ext = Path.GetExtension(safeName).ToLowerInvariant();
        var stored = $"{Guid.NewGuid():N}{ext}";

        var dir = Path.Combine(Root, employeeId.ToString());
        Directory.CreateDirectory(dir);
        var fullPath = Path.Combine(dir, stored);

        await using (var fs = System.IO.File.Create(fullPath))
            await file.CopyToAsync(fs);

        Guid? uploaderId = null;
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(uid, out var parsed)) uploaderId = parsed;

        var doc = new EmployeeDocument
        {
            EmployeeId = employeeId,
            Type = type,
            FileName = safeName,
            ContentType = file.ContentType,
            SizeBytes = file.Length,
            StoragePath = Path.Combine(employeeId.ToString(), stored),
            Description = description,
            ExpiresOn = expiresOn,
            UploadedByUserId = uploaderId,
        };
        db.EmployeeDocuments.Add(doc);
        await db.SaveChangesAsync();
        return Created($"/api/v1/employees/{employeeId}/documents/{doc.Id}", new { doc.Id });
    }

    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid employeeId, Guid id)
    {
        var doc = await db.EmployeeDocuments
            .FirstOrDefaultAsync(d => d.Id == id && d.EmployeeId == employeeId);
        if (doc == null) return NotFound();
        var fullPath = Path.Combine(Root, doc.StoragePath);
        if (!System.IO.File.Exists(fullPath)) return NotFound();
        var stream = System.IO.File.OpenRead(fullPath);
        return File(stream, doc.ContentType, doc.FileName);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid employeeId, Guid id)
    {
        var doc = await db.EmployeeDocuments
            .FirstOrDefaultAsync(d => d.Id == id && d.EmployeeId == employeeId);
        if (doc == null) return NotFound();
        var fullPath = Path.Combine(Root, doc.StoragePath);
        if (System.IO.File.Exists(fullPath))
        {
            try { System.IO.File.Delete(fullPath); } catch { /* swallow — row gone is the source of truth */ }
        }
        db.EmployeeDocuments.Remove(doc);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
