using WBP.Application.Administration;
using WBP.Application.Bookings;

namespace WBP.Application.Reports;

public sealed class BookingReports(IBookingReportStore store)
{
    public async Task<PageResult<UtilizationRow>> UtilizationAsync(BookingReportQuery query,
        CancellationToken cancellationToken)
    {
        var (start, end) = GetReportWindow(query);
        var data = await store.ReadUtilizationAsync(query, start, end, cancellationToken);
        var bookedMinutesByResource = data.Reservations.ToLookup(reservation => reservation.ResourceId);
        var rows = new List<UtilizationRow>();
        foreach (var group in data.Resources.GroupBy(resource => new { resource.OfficeId, resource.OfficeName, resource.Type }))
        {
            var resourceCount = group.Count();
            var availableMinutes = (end - start).TotalMinutes * resourceCount;
            var bookedMinutes = 0.0;
            foreach (var resource in group)
            {
                foreach (var reservation in bookedMinutesByResource[resource.ResourceId])
                {
                    var clippedStart = reservation.StartTimeUtc > start ? reservation.StartTimeUtc : start;
                    var clippedEnd = reservation.EndTimeUtc < end ? reservation.EndTimeUtc : end;
                    bookedMinutes += (clippedEnd - clippedStart).TotalMinutes;
                }
            }
            rows.Add(new UtilizationRow(group.Key.OfficeId, group.Key.OfficeName, group.Key.Type, resourceCount,
                availableMinutes, Math.Round(bookedMinutes, 2), Math.Round(100 * bookedMinutes / availableMinutes, 2)));
        }

        var items = rows.OrderBy(row => row.OfficeName).ThenBy(row => row.OfficeId).ThenBy(row => row.Type)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return new PageResult<UtilizationRow>(items, query.Page, query.PageSize, rows.Count);
    }

    public Task<PageResult<MostBookedResource>> MostBookedAsync(BookingReportQuery query, CancellationToken cancellationToken)
    {
        var (start, end) = GetReportWindow(query);
        return store.ReadMostBookedAsync(query, start, end, cancellationToken);
    }

    private static (DateTime Start, DateTime End) GetReportWindow(BookingReportQuery query)
    {
        var start = query.StartDateUtc!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = query.EndDateUtc!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        if (end <= start)
        {
            throw new BookingException(BookingError.InvalidRequest, "The end date must follow the start date.");
        }
        return (start, end);
    }
}
