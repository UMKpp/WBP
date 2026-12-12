using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/teams")]
[Authorize(Policy = AuthConfiguration.AdminAccess)]
[AdministrationErrors]
public sealed class TeamsController(IAdministrationService administration) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<TeamDetails>> List([FromQuery] PageQuery query, CancellationToken cancellationToken) =>
        administration.ListTeamsAsync(query, cancellationToken);

    [HttpPut("{teamId:guid}/manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetManager(Guid teamId, SetTeamManagerRequest request, CancellationToken cancellationToken)
    {
        await administration.SetTeamManagerAsync(teamId, request, cancellationToken);
        return NoContent();
    }
}
