using WBP.Domain.Enums;

namespace WBP.Domain.Entities;

public class Booking
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ResourceId { get; set; }

    /// <summary>The booking start in UTC.</summary>
    public DateTime StartTimeUtc { get; set; }

    /// <summary>The booking end in UTC.</summary>
    public DateTime EndTimeUtc { get; set; }
    public BookingStatus Status { get; set; }
    public Guid? RecurrenceId { get; set; }

    public Resource Resource { get; set; } = null!;
    public BookingRecurrence? Recurrence { get; set; }
    public ICollection<BookingAuditLog> AuditLogs { get; } = new List<BookingAuditLog>();
    public ICollection<Notification> Notifications { get; } = new List<Notification>();
}
