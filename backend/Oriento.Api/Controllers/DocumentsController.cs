using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>Documents attached to cargo files (BLs, manifests, customs, T1, release orders…).</summary>
[Route("api/documents")]
public class DocumentsController(AppDbContext db, IConfiguration config) : ApiControllerBase
{
    private const long MaxBytes = 25 * 1024 * 1024;
    private string StorageRoot => config["Storage:DocumentsPath"] ?? Path.Combine(AppContext.BaseDirectory, "uploads");

    [HttpGet]
    [Authorize(Policy = Permissions.Staff)]
    public async Task<List<DocumentDto>> List([FromQuery] string? fileNo, CancellationToken ct)
    {
        var q = db.Documents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(fileNo)) q = q.Where(d => d.FileNo == fileNo);
        return (await q.OrderByDescending(d => d.UploadedAt).ToListAsync(ct)).Select(d => d.ToDto()).ToList();
    }

    [HttpPost]
    [Authorize(Policy = Permissions.ManageFiles)]
    [RequestSizeLimit(MaxBytes)]
    public async Task<ActionResult<DocumentDto>> Upload([FromForm] string fileNo, [FromForm] string type, [FromForm] string? blNo, IFormFile? file, CancellationToken ct)
    {
        var cargo = await db.Files.Include(f => f.BillsOfLading).SingleOrDefaultAsync(f => f.FileNo == fileNo, ct)
                    ?? throw DomainException.NotFound($"File {fileNo}");
        if (!DocumentTypes.All.Contains(type)) throw new DomainException($"Unknown document type '{type}'.");
        if (!string.IsNullOrWhiteSpace(blNo) && cargo.BillsOfLading.All(b => b.BlNo != blNo))
            throw new DomainException($"BL {blNo} is not on file {fileNo}.");
        if (file is null || file.Length == 0) throw new DomainException("Choose a file to upload.");
        if (file.Length > MaxBytes) throw new DomainException("Files must be 25 MB or smaller.");

        Directory.CreateDirectory(StorageRoot);
        var stored = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName)}";
        await using (var fs = System.IO.File.Create(Path.Combine(StorageRoot, stored)))
            await file.CopyToAsync(fs, ct);

        var doc = new CargoDocument
        {
            FileNo = fileNo, BlNo = string.IsNullOrWhiteSpace(blNo) ? null : blNo, Type = type,
            FileName = Path.GetFileName(file.FileName), StoredName = stored, ContentType = file.ContentType, SizeBytes = file.Length
        };
        db.Documents.Add(doc);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Download), new { id = doc.Id }, doc.ToDto());
    }

    /// <summary>Staff may download any document; a client user only documents on their own files.</summary>
    [HttpGet("{id:int}/download")]
    [Authorize(Policy = Permissions.ViewPortal)]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        var d = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw DomainException.NotFound("Document");
        if (!User.Can(Permissions.Staff))
        {
            var client = User.ClientOf();
            // Same answer as a missing document, so clients cannot probe other clients' ids.
            if (client is null || !await db.Files.AnyAsync(f => f.FileNo == d.FileNo && f.Client == client, ct))
                throw DomainException.NotFound("Document");
        }
        if (d.StoredName is null) throw DomainException.NotFound($"The scanned copy of {d.FileName}");
        var path = Path.Combine(StorageRoot, d.StoredName);
        if (!System.IO.File.Exists(path)) throw DomainException.NotFound($"The stored copy of {d.FileName}");
        return PhysicalFile(path, d.ContentType ?? "application/octet-stream", d.FileName);
    }
}
