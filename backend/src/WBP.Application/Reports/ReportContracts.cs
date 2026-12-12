using System.ComponentModel.DataAnnotations;
using WBP.Application.Administration;
using WBP.Domain.Enums;

namespace WBP.Application.Reports;

public sealed class BookingReportQuery : PageQuery
{
    [Required]
    public DateOnly? StartDateUtc { get; init; }

    [Required]
    public DateOnly? EndDateUtc { get; init; }

    public Guid? OfficeId { get; init; }

    [EnumDataType(typeof(ResourceType))]
    public ResourceType? Type { get; init; }
}

public sealed record ReportResource(Guid ResourceId, Guid OfficeId, string OfficeName, ResourceType Type);
public sealed record ReportReservation(Guid ResourceId, DateTime StartTimeUtc, DateTime EndTimeUtc);
public sealed record UtilizationData(IReadOnlyList<ReportResource> Resources, IReadOnlyList<ReportReservation> Reservations);
public sealed record UtilizationRow(Guid OfficeId, string OfficeName, ResourceType Type, int ResourceCount,
    double AvailableMinutes, double BookedMinutes, double UtilizationPercentage);
public sealed record MostBookedResource(Guid ResourceId, string ResourceName, Guid OfficeId, string OfficeName,
    ResourceType Type, int BookingCount);

public interface IBookingReportStore
{
    Task<UtilizationData> ReadUtilizationAsync(BookingReportQuery query, DateTime start, DateTime end,
        CancellationToken cancellationToken);
    Task<PageResult<MostBookedResource>> ReadMostBookedAsync(BookingReportQuery query, DateTime start, DateTime end,
        CancellationToken cancellationToken);
}
