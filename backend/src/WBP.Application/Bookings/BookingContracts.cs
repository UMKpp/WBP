using System.ComponentModel.DataAnnotations;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Application.Bookings;

public sealed record SaveBookingRequest(
    [Required] Guid? ResourceId,
    [Required] DateTime? StartTimeUtc,
    [Required] DateTime? EndTimeUtc);

public sealed class BookingListQuery
{
    [Range(1, int.MaxValue / 100)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    [EnumDataType(typeof(BookingStatus))]
    public BookingStatus? Status { get; init; }
}

public sealed class AvailabilityQuery
{
    public Guid? OfficeId { get; init; }

    [Required]
    public DateOnly? DateUtc { get; init; }

    [Required]
    public TimeOnly? StartTimeUtc { get; init; }

    [Required]
    public TimeOnly? EndTimeUtc { get; init; }

    [EnumDataType(typeof(ResourceType))]
    public ResourceType? Type { get; init; }

    [Range(1, int.MaxValue)]
    public int? MinimumCapacity { get; init; }

    public Guid[] AmenityIds { get; init; } = [];
}

public sealed record BookingDetails(Guid Id, Guid ResourceId, string ResourceName,
    DateTime StartTimeUtc, DateTime EndTimeUtc, BookingStatus Status)
{
    public Guid? RecurrenceId { get; init; }
}

public sealed record BookingPage(IReadOnlyList<BookingDetails> Items, int Page, int PageSize, int TotalCount);
public sealed record UpcomingBookingDetails(Guid Id, string EmployeeName, string ResourceName, ResourceType ResourceType,
    string OfficeName, int FloorNumber, DateTime StartTimeUtc, DateTime EndTimeUtc, BookingStatus Status);
public sealed record AvailabilityAmenity(Guid Id, string Name);
public sealed record AvailabilityResource(Guid Id, string Name, ResourceType Type, int Capacity,
    Guid OfficeId, Guid FloorId, IReadOnlyList<AvailabilityAmenity> Amenities);

public sealed record AvailabilitySlot(DateTime StartTimeUtc, DateTime EndTimeUtc, bool IsAvailable);
public sealed record ResourceAvailability(AvailabilityResource Resource, IReadOnlyList<AvailabilitySlot> Slots);
public sealed record ReservedTime(Guid ResourceId, DateTime StartTimeUtc, DateTime EndTimeUtc);

public interface IBookingStore
{
    Task<T> WriteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken);
    Task<Resource?> FindResourceAsync(Guid resourceId, CancellationToken cancellationToken);
    Task<Policy?> GetPolicyAsync(CancellationToken cancellationToken);
    Task<Booking?> FindOwnedBookingAsync(Guid userId, Guid bookingId, bool trackChanges, CancellationToken cancellationToken);
    Task<BookingPage> ListOwnedBookingsAsync(Guid userId, BookingListQuery query, bool isHistory,
        DateTime nowUtc, CancellationToken cancellationToken);
    Task<PageResult<UpcomingBookingDetails>> ListUpcomingBookingsAsync(PageQuery query, DateTime nowUtc,
        CancellationToken cancellationToken);
    Task<bool> HasElapsedApprovedBookingsAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken);
    Task<List<Booking>> ListElapsedApprovedBookingsAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken);
    Task<int> CountActiveBookingsAsync(Guid userId, Guid? excludedBookingId, DateTime nowUtc,
        CancellationToken cancellationToken);
    Task<bool> HasOverlapAsync(Guid resourceId, Guid? excludedBookingId, DateTime startTimeUtc, DateTime endTimeUtc,
        CancellationToken cancellationToken);
    Task<List<AvailabilityResource>> ListAvailabilityResourcesAsync(AvailabilityQuery query, CancellationToken cancellationToken);
    Task<List<ReservedTime>> ListReservedTimesAsync(Guid[] resourceIds, DateTime startTimeUtc, DateTime endTimeUtc,
        CancellationToken cancellationToken);
    Task<Booking?> FindTeamBookingAsync(Guid managerId, Guid bookingId, CancellationToken cancellationToken);
    Task<bool> HasElapsedTeamApprovedBookingsAsync(Guid managerId, DateTime nowUtc, CancellationToken cancellationToken);
    Task<List<Booking>> ListElapsedTeamApprovedBookingsAsync(Guid managerId, DateTime nowUtc, CancellationToken cancellationToken);
    Task<TeamBookingPage> ListTeamBookingsAsync(Guid managerId, BookingListQuery query, CancellationToken cancellationToken);
    Task<List<Guid>> FindTeamApproversAsync(Guid userId, CancellationToken cancellationToken);
    Task<BookingRecurrence?> FindRecurrenceAsync(Guid recurrenceId, CancellationToken cancellationToken);
    Task<BookingAuditPage> ListAuditAsync(Guid bookingId, Guid? ownerId, AuditListQuery query, CancellationToken cancellationToken);
    void AddRecurrence(BookingRecurrence recurrence);
    void AddNotification(Notification notification);
    void AddBooking(Booking booking);
    void AddAuditLog(BookingAuditLog auditLog);
}

public enum BookingError
{
    InvalidRequest,
    NotFound,
    Conflict
}

public sealed class BookingException(BookingError error, string message) : Exception(message)
{
    public BookingError Error { get; } = error;
}
