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

    [HttpPost]
    [ProducesResponseType<TeamDetails>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TeamDetails>> Create(CreateTeamRequest request, CancellationToken cancellationToken)
    {
        var team = await administration.CreateTeamAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, team);
    }

    [HttpDelete("{teamId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid teamId, CancellationToken cancellationToken)
    {
        await administration.DeleteTeamAsync(teamId, cancellationToken);
        return NoContent();
    }

    [HttpPut("{teamId:guid}/manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetManager(Guid teamId, SetTeamManagerRequest request, CancellationToken cancellationToken)
    {
        await administration.SetTeamManagerAsync(teamId, request, cancellationToken);
        return NoContent();
    }
}
