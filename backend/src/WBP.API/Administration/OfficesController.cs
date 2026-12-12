using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/offices")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[AdministrationErrors]
public sealed class OfficesController(ICatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<OfficeDetails>> List([FromQuery] PageQuery query, CancellationToken cancellationToken) =>
        catalog.ListOfficesAsync(query, cancellationToken);

    [HttpGet("{officeId:guid}")]
    public Task<OfficeDetails> Get(Guid officeId, CancellationToken cancellationToken) =>
        catalog.GetOfficeAsync(officeId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType<OfficeDetails>(StatusCodes.Status201Created)]
    public async Task<ActionResult<OfficeDetails>> Create(SaveOfficeRequest request, CancellationToken cancellationToken)
    {
        var details = await catalog.SaveOfficeAsync(null, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { officeId = details.Id }, details);
    }

    [HttpPut("{officeId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    public Task<OfficeDetails> Update(Guid officeId, SaveOfficeRequest request, CancellationToken cancellationToken) =>
        catalog.SaveOfficeAsync(officeId, request, cancellationToken);

    [HttpDelete("{officeId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid officeId, CancellationToken cancellationToken)
    {
        await catalog.DeleteOfficeAsync(officeId, cancellationToken);
        return NoContent();
    }
}
