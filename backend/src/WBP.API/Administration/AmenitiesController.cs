using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/amenities")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[AdministrationErrors]
public sealed class AmenitiesController(ICatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<AmenityDetails>> List([FromQuery] PageQuery query, CancellationToken cancellationToken) =>
        catalog.ListAmenitiesAsync(query, cancellationToken);

    [HttpGet("{amenityId:guid}")]
    public Task<AmenityDetails> Get(Guid amenityId, CancellationToken cancellationToken) =>
        catalog.GetAmenityAsync(amenityId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType<AmenityDetails>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AmenityDetails>> Create(SaveAmenityRequest request, CancellationToken cancellationToken)
    {
        var details = await catalog.SaveAmenityAsync(null, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { amenityId = details.Id }, details);
    }

    [HttpPut("{amenityId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    public Task<AmenityDetails> Update(Guid amenityId, SaveAmenityRequest request, CancellationToken cancellationToken) =>
        catalog.SaveAmenityAsync(amenityId, request, cancellationToken);

    [HttpDelete("{amenityId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid amenityId, CancellationToken cancellationToken)
    {
        await catalog.DeleteAmenityAsync(amenityId, cancellationToken);
        return NoContent();
    }
}
