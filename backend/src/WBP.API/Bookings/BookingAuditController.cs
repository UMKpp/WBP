using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Bookings;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/admin/bookings")]
[Authorize(Policy = AuthConfiguration.AdminAccess)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[BookingErrors]
public sealed class BookingAuditController(BookingService bookings) : ControllerBase
{
    [HttpGet("{bookingId:guid}/audit")]
    public Task<BookingAuditPage> List(Guid bookingId, [FromQuery] AuditListQuery query, CancellationToken cancellationToken) =>
        bookings.ListAuditAsync(bookingId, ownerId: null, query, cancellationToken);
}
