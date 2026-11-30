using Oriento.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Manifest register: cargo files, their bills of lading and release orders.</summary>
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
        var result = await files.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { fileNo = result.File.FileNo }, result);
    }

    [HttpPut("{fileNo}")]
    [Authorize(Policy = Permissions.ManageFiles)]
    public Task<SaveFileResult> Update(string fileNo, SaveFileRequest request, CancellationToken ct) =>
        files.UpdateAsync(fileNo, request, ct);

    [HttpGet("{fileNo}/release-orders")]
    public Task<List<ReleaseOrderDto>> ReleaseOrders(string fileNo, CancellationToken ct) =>
        files.ListReleaseOrdersAsync(fileNo, ct);

    [HttpPost("{fileNo}/release-orders")]
    [Authorize(Policy = Permissions.ManageFiles)]
    public Task<ReleaseOrderDto> CreateReleaseOrder(string fileNo, CreateReleaseOrderRequest request, CancellationToken ct) =>
        files.CreateReleaseOrderAsync(fileNo, request, ct);
}

[Route("api/release-orders")]
[Authorize(Policy = Permissions.Staff)]
public class ReleaseOrdersController(FileService files) : ApiControllerBase
{
    [HttpGet]
    public Task<List<ReleaseOrderDto>> List([FromQuery] string? fileNo, CancellationToken ct) =>
        files.ListReleaseOrdersAsync(fileNo, ct);
}
