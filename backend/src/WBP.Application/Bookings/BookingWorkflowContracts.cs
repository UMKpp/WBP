using System.ComponentModel.DataAnnotations;
using WBP.Domain.Enums;

namespace WBP.Application.Bookings;

public sealed record RecurringBookingRequest(
    [Required] Guid? ResourceId,
    [Required] DateTime? StartTimeUtc,
    [Required] DateTime? EndTimeUtc,
    [Range(1, WBP.Domain.Entities.BookingRecurrence.MaximumOccurrences)] int OccurrenceCount);

public sealed record BookingOccurrence(int Number, DateTime StartTimeUtc, DateTime EndTimeUtc,
    BookingDetails? Booking, string? Error, string? Message);

public sealed record RecurringBookingResult(Guid? RecurrenceId, IReadOnlyList<BookingOccurrence> Occurrences);
public sealed record TeamBookingDetails(BookingDetails Booking, Guid UserId, string FullName, Guid TeamId);
public sealed record TeamBookingPage(IReadOnlyList<TeamBookingDetails> Items, int Page, int PageSize, int TotalCount);

public enum ManagerDecision
{
    Approve = 1,
    Reject = 2
}

public sealed record BookingDecisionRequest(
    [Required, EnumDataType(typeof(ManagerDecision))] ManagerDecision? Decision,
    [StringLength(500)] string? Reason);

public sealed record BookingAuditDetails(Guid Id, Guid BookingId, Guid ChangedByUserId, string Action,
    string? PreviousValues, string? NewValues, DateTime ChangedAtUtc);

public sealed record BookingAuditPage(IReadOnlyList<BookingAuditDetails> Items, int Page, int PageSize, int TotalCount);

public sealed class AuditListQuery
{
    [Range(1, int.MaxValue / 100)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;
}
