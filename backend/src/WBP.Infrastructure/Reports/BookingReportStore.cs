using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;
using WBP.Application.Reports;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Administration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Reports;

public sealed class BookingReportStore(ApplicationDbContext database) : IBookingReportStore
{
    public async Task<UtilizationData> ReadUtilizationAsync(BookingReportQuery query, DateTime start, DateTime end,
        CancellationToken cancellationToken)
    {
        var resources = await FilterResources(query).Where(resource => resource.IsActive)
            .Select(resource => new ReportResource(resource.Id, resource.Floor.OfficeId, resource.Floor.Office.Name, resource.Type))
            .ToListAsync(cancellationToken);
        var resourceIds = resources.Select(resource => resource.ResourceId).ToArray();
        var reservations = await Reservations(start, end).Where(booking => resourceIds.Contains(booking.ResourceId))
            .Select(booking => new ReportReservation(booking.ResourceId, booking.StartTimeUtc, booking.EndTimeUtc))
            .ToListAsync(cancellationToken);
        return new UtilizationData(resources, reservations);
    }

    public Task<PageResult<MostBookedResource>> ReadMostBookedAsync(BookingReportQuery query, DateTime start, DateTime end,
        CancellationToken cancellationToken)
    {
        var bookingCounts = Reservations(start, end).GroupBy(booking => booking.ResourceId)
            .Select(group => new { ResourceId = group.Key, BookingCount = group.Count() });
        var ranking = from resource in FilterResources(query)
            join count in bookingCounts on resource.Id equals count.ResourceId
            orderby count.BookingCount descending, resource.Name, resource.Id
            select new MostBookedResource(resource.Id, resource.Name, resource.Floor.OfficeId,
                resource.Floor.Office.Name, resource.Type, count.BookingCount);

        return DatabasePage.ReadAsync(ranking, query, cancellationToken);
    }

    private IQueryable<Booking> Reservations(DateTime start, DateTime end) =>
        database.Bookings.AsNoTracking().Where(booking =>
            (booking.Status == BookingStatus.Approved || booking.Status == BookingStatus.Completed) &&
            booking.StartTimeUtc < end && booking.EndTimeUtc > start);

    private IQueryable<Resource> FilterResources(BookingReportQuery query)
    {
        var resources = database.Resources.AsNoTracking();
        if (query.OfficeId is Guid officeId)
        {
            resources = resources.Where(resource => resource.Floor.OfficeId == officeId);
        }
        if (query.Type is ResourceType type)
        {
            resources = resources.Where(resource => resource.Type == type);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            resources = resources.Where(resource => resource.Name.Contains(search) || resource.Floor.Office.Name.Contains(search));
        }
        return resources;
    }
}
