using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Oriento.Api.Common;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Manifest register: cargo files and their bills of lading.</summary>
[Route("api/files")]
[Authorize(Policy = Permissions.Staff)]
public class FilesController(FileService files) : ApiControllerBase
{
    [HttpGet]
    public Task<List<CargoFileDto>> List(CancellationToken ct) => files.ListAsync(ct);

    [HttpGet("{fileNo}")]
    public Task<CargoFileDto> Get(string fileNo, CancellationToken ct) => files.GetAsync(fileNo, ct);

    [HttpPost]
    [Authorize(Policy = Permissions.ManageFiles)]
    public async Task<ActionResult<SaveFileResult>> Create(SaveFileRequest request, CancellationToken ct)
    {
        var result = await files.CreateAsync(request, CurrentUser, ct);
        return CreatedAtAction(nameof(Get), new { fileNo = result.File.FileNo }, result);
    }

    [HttpPut("{fileNo}")]
    [Authorize(Policy = Permissions.ManageFiles)]
    public Task<SaveFileResult> Update(string fileNo, SaveFileRequest request, CancellationToken ct) =>
        files.UpdateAsync(fileNo, request, ct);
}
