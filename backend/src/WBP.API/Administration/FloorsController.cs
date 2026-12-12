using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/floors")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[AdministrationErrors]
public sealed class FloorsController(ICatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<FloorDetails>> List([FromQuery] FloorQuery query, CancellationToken cancellationToken) =>
        catalog.ListFloorsAsync(query, cancellationToken);

    [HttpGet("{floorId:guid}")]
    public Task<FloorDetails> Get(Guid floorId, CancellationToken cancellationToken) =>
        catalog.GetFloorAsync(floorId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType<FloorDetails>(StatusCodes.Status201Created)]
    public async Task<ActionResult<FloorDetails>> Create(SaveFloorRequest request, CancellationToken cancellationToken)
    {
        var details = await catalog.SaveFloorAsync(null, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { floorId = details.Id }, details);
    }

    [HttpPut("{floorId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    public Task<FloorDetails> Update(Guid floorId, SaveFloorRequest request, CancellationToken cancellationToken) =>
        catalog.SaveFloorAsync(floorId, request, cancellationToken);

    [HttpDelete("{floorId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid floorId, CancellationToken cancellationToken)
    {
        await catalog.DeleteFloorAsync(floorId, cancellationToken);
        return NoContent();
    }
}
