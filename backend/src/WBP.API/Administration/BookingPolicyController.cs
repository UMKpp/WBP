using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[ApiController]
[Route("api/v1/booking-policy")]
[Authorize(Policy = AuthConfiguration.AdminAccess)]
[AdministrationErrors]
public sealed class BookingPolicyController(IAdministrationService administration) : ControllerBase
{
    [HttpGet]
    public Task<BookingPolicyDetails> Get(CancellationToken cancellationToken) =>
        administration.GetPolicyAsync(cancellationToken);

    [HttpPut]
    public Task<BookingPolicyDetails> Update(SaveBookingPolicyRequest request, CancellationToken cancellationToken) =>
        administration.SavePolicyAsync(request, cancellationToken);
}
