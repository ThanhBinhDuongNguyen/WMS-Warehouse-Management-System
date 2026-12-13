using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Api.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(WmsCsrfFilter))]
[Route("api/wms/work-orders/{workOrderId:guid}")]
public sealed class WorkOrderEvidenceController(WmsDbContext db) : ControllerBase
{
    private const int MaxBytes = 5 * 1024 * 1024;

    [HttpGet("evidence")]
    public async Task<IActionResult> List(Guid workOrderId, CancellationToken ct)
    {
        if (!await db.WorkOrders.AnyAsync(x => x.Id == workOrderId && (x.Kind == WorkKind.Rma || x.Kind == WorkKind.Receipt), ct)) return NotFound();
        var items = await db.WorkOrderEvidence.AsNoTracking().Where(x => x.WorkOrderId == workOrderId)
            .Select(x => new { x.Id, x.FileName, x.ContentType, size = x.Content.Length, x.Sha256, x.UploadedBy, x.CreatedAt }).ToListAsync(ct);
        return Ok(items.OrderByDescending(x => x.CreatedAt));
    }

    [HttpPost("evidence"), Authorize(Roles = WmsRoles.Write), RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Upload(Guid workOrderId, [FromForm] IFormFile file, CancellationToken ct)
    {
        var work = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == workOrderId && (x.Kind == WorkKind.Rma || x.Kind == WorkKind.Receipt), ct);
        if (work is null) return NotFound();
        if (file.Length is <= 0 or > MaxBytes) return BadRequest(new { error = "Chọn file không rỗng, tối đa 5 MB." });
        var name = Path.GetFileName(file.FileName).Replace("\r", "").Replace("\n", "").Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) return BadRequest(new { error = "Tên file không hợp lệ hoặc dài quá 200 ký tự." });
        await using var input = file.OpenReadStream();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Length + read > MaxBytes) return BadRequest(new { error = "File vượt quá 5 MB." });
            output.Write(buffer, 0, read);
        }
        var bytes = output.ToArray();
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var type = EvidenceFiles.DetectType(bytes, extension);
        if (type is null) return BadRequest(new { error = "Chỉ nhận ảnh PNG/JPEG/WebP hoặc PDF có nội dung đúng định dạng." });
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var existing = await db.WorkOrderEvidence.AsNoTracking().SingleOrDefaultAsync(x => x.WorkOrderId == workOrderId && x.Sha256 == hash, ct);
        if (existing is not null) return Ok(Metadata(existing));
        var item = new WorkOrderEvidence { WorkOrderId = workOrderId, FileName = name, ContentType = type, Content = bytes, Sha256 = hash, UploadedBy = User.Identity!.Name! };
        db.WorkOrderEvidence.Add(item);
        db.AuditEvents.Add(new AuditEvent { WorkOrderId = workOrderId, Actor = item.UploadedBy, Action = "Evidence uploaded", Detail = $"{work.Code}: {name} ({bytes.Length} bytes, SHA-256 {hash})." });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var duplicate = await db.WorkOrderEvidence.AsNoTracking().SingleOrDefaultAsync(x => x.WorkOrderId == workOrderId && x.Sha256 == hash, ct);
            if (duplicate is null) throw;
            return Ok(Metadata(duplicate));
        }
        return Created($"/api/wms/work-orders/{workOrderId}/evidence/{item.Id}", Metadata(item));
    }

    [HttpGet("evidence/{evidenceId:guid}")]
    public async Task<IActionResult> Download(Guid workOrderId, Guid evidenceId, CancellationToken ct)
    {
        if (!await db.WorkOrders.AnyAsync(x => x.Id == workOrderId && (x.Kind == WorkKind.Rma || x.Kind == WorkKind.Receipt), ct)) return NotFound();
        var item = await db.WorkOrderEvidence.AsNoTracking().SingleOrDefaultAsync(x => x.Id == evidenceId && x.WorkOrderId == workOrderId, ct);
        return item is null ? NotFound() : File(item.Content, item.ContentType, item.FileName);
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(Guid workOrderId, CancellationToken ct)
    {
        var work = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == workOrderId, ct);
        if (work is null) return NotFound();
        // Existing logs have no FK: match complete document-code boundaries, never a partial code.
        var rows = await db.AuditEvents.AsNoTracking().Where(x => x.WorkOrderId == workOrderId ||
            (x.WorkOrderId == null && (x.Detail == work.Code || x.Detail.StartsWith(work.Code + " ") || x.Detail.StartsWith(work.Code + ":"))))
            .Select(x => new { x.Id, x.Action, x.Actor, x.Detail, x.CreatedAt }).ToListAsync(ct);
        return Ok(rows.OrderByDescending(x => x.CreatedAt).Take(200));
    }

    private static object Metadata(WorkOrderEvidence x) => new { x.Id, x.FileName, x.ContentType, size = x.Content.Length, x.Sha256, x.UploadedBy, x.CreatedAt };

}
