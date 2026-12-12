using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/users")]
[Authorize(Policy = AuthConfiguration.AdminAccess)]
[AdministrationErrors]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController(IAdministrationService administration) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<UserDetails>> List([FromQuery] UserQuery query, CancellationToken cancellationToken) =>
        administration.ListUsersAsync(query, cancellationToken);

    [HttpPut("{userId:guid}/role")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetRole(Guid userId, SetUserRoleRequest request, CancellationToken cancellationToken)
    {
        await administration.SetUserRoleAsync(userId, request, Guid.Parse(User.Identity!.Name!), cancellationToken);
        return NoContent();
    }

    [HttpPut("{userId:guid}/team")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetTeam(Guid userId, SetUserTeamRequest request, CancellationToken cancellationToken)
    {
        await administration.SetUserTeamAsync(userId, request, cancellationToken);
        return NoContent();
    }
}
