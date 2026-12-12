using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Application.Reports;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/admin/reports")]
[Authorize(Policy = AuthConfiguration.AdminAccess)]
[BookingErrors]
public sealed class BookingReportsController(BookingReports reports) : ControllerBase
{
    [HttpGet("utilization")]
    public Task<PageResult<UtilizationRow>> Utilization([FromQuery] BookingReportQuery query, CancellationToken cancellationToken) =>
        reports.UtilizationAsync(query, cancellationToken);

    [HttpGet("most-booked-resources")]
    public Task<PageResult<MostBookedResource>> MostBooked([FromQuery] BookingReportQuery query,
        CancellationToken cancellationToken) => reports.MostBookedAsync(query, cancellationToken);
}
