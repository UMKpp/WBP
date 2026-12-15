using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Application.Bookings;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/bookings")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[BookingErrors]
public sealed class BookingsController(BookingService bookings) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.Identity!.Name!);

    [HttpPost]
    [ProducesResponseType<BookingDetails>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookingDetails>> Create(SaveBookingRequest request, CancellationToken cancellationToken)
    {
        var booking = await bookings.CreateAsync(UserId, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { bookingId = booking.Id }, booking);
    }

    [HttpGet]
    public Task<BookingPage> List([FromQuery] BookingListQuery query, CancellationToken cancellationToken) =>
        bookings.ListAsync(UserId, query, isHistory: false, cancellationToken);

    [HttpGet("/api/v1/admin/bookings/upcoming")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    public Task<PageResult<UpcomingBookingDetails>> ListUpcoming([FromQuery] PageQuery query, CancellationToken cancellationToken) =>
        bookings.ListUpcomingBookingsAsync(query, cancellationToken);

    [HttpPost("recurring")]
    public Task<RecurringBookingResult> CreateRecurring(RecurringBookingRequest request, CancellationToken cancellationToken) =>
        bookings.CreateRecurringAsync(UserId, request, cancellationToken);

    [HttpGet("{bookingId:guid}/audit")]
    public Task<BookingAuditPage> Audit(Guid bookingId, [FromQuery] AuditListQuery query, CancellationToken cancellationToken) =>
        bookings.ListAuditAsync(bookingId, UserId, query, cancellationToken);

    [HttpGet("history")]
    public Task<BookingPage> History([FromQuery] BookingListQuery query, CancellationToken cancellationToken) =>
        bookings.ListAsync(UserId, query, isHistory: true, cancellationToken);

    [HttpGet("{bookingId:guid}")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<BookingDetails> Get(Guid bookingId, CancellationToken cancellationToken) =>
        bookings.GetAsync(UserId, bookingId, cancellationToken);

    [HttpPut("{bookingId:guid}")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BookingDetails> Update(Guid bookingId, SaveBookingRequest request, CancellationToken cancellationToken) =>
        bookings.UpdateAsync(UserId, bookingId, request, cancellationToken);

    [HttpPost("{bookingId:guid}/cancel")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BookingDetails> Cancel(Guid bookingId, CancellationToken cancellationToken) =>
        bookings.CancelAsync(UserId, bookingId, cancellationToken);
}
