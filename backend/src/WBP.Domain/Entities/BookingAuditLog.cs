namespace WBP.Domain.Entities;

public class BookingAuditLog
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid ChangedByUserId { get; set; }
    public required string Action { get; set; }
    public string? PreviousValues { get; set; }
    public string? NewValues { get; set; }

    /// <summary>The time the change occurred, in UTC.</summary>
    public DateTime ChangedAtUtc { get; set; }

    public Booking Booking { get; set; } = null!;
}
