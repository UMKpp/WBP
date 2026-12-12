using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Bookings;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/manager/bookings")]
[Authorize(Policy = AuthConfiguration.ManagerAccess)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[BookingErrors]
public sealed class ManagerBookingsController(BookingService bookings) : ControllerBase
{
    private Guid ManagerId => Guid.Parse(User.Identity!.Name!);

    [HttpGet]
    public Task<TeamBookingPage> List([FromQuery] BookingListQuery query, CancellationToken cancellationToken) =>
        bookings.ListTeamAsync(ManagerId, query, cancellationToken);

    [HttpPost("{bookingId:guid}/decision")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BookingDetails> Decide(Guid bookingId, BookingDecisionRequest request, CancellationToken cancellationToken) =>
        bookings.DecideAsync(ManagerId, bookingId, request, cancellationToken);
}
