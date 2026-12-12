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
}
