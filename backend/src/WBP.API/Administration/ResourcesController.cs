using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/resources")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[AdministrationErrors]
public sealed class ResourcesController(ICatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<ResourceDetails>> List([FromQuery] ResourceQuery query, CancellationToken cancellationToken) =>
        catalog.ListResourcesAsync(query, User.IsInRole(AuthConfiguration.Admin), cancellationToken);

    [HttpGet("{resourceId:guid}")]
    public Task<ResourceDetails> Get(Guid resourceId, CancellationToken cancellationToken) =>
        catalog.GetResourceAsync(resourceId, User.IsInRole(AuthConfiguration.Admin), cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType<ResourceDetails>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ResourceDetails>> Create(SaveResourceRequest request, CancellationToken cancellationToken)
    {
        var resource = await catalog.SaveResourceAsync(null, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { resourceId = resource.Id }, resource);
    }

    [HttpPut("{resourceId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    public Task<ResourceDetails> Update(Guid resourceId, SaveResourceRequest request, CancellationToken cancellationToken) =>
        catalog.SaveResourceAsync(resourceId, request, cancellationToken);

    [HttpDelete("{resourceId:guid}")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid resourceId, CancellationToken cancellationToken)
    {
        await catalog.DeleteResourceAsync(resourceId, cancellationToken);
        return NoContent();
    }

    [HttpPatch("{resourceId:guid}/status")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetStatus(Guid resourceId, SetResourceStatusRequest request, CancellationToken cancellationToken)
    {
        await catalog.SetResourceStatusAsync(resourceId, request, cancellationToken);
        return NoContent();
    }
}
