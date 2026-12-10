namespace WBP.Domain.Entities;

public class BookingAuditLog
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid ChangedBy { get; set; }
    public required string Action { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }

    /// <summary>The time the change occurred, in UTC.</summary>
    public DateTime ChangedAt { get; set; }

    public Booking Booking { get; set; } = null!;
}
