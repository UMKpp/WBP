using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Bookings;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/availability")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[BookingErrors]
public sealed class AvailabilityController(BookingService bookings) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ResourceAvailability>> Search([FromQuery] AvailabilityQuery query,
        CancellationToken cancellationToken) => bookings.SearchAsync(query, cancellationToken);
}
