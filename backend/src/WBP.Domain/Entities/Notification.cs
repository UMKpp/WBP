namespace WBP.Domain.Entities;

public class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? BookingId { get; set; }
    public required string Message { get; set; }
    public bool IsRead { get; set; }

    /// <summary>The creation time in UTC.</summary>
    public DateTime CreatedAtUtc { get; set; }

    public Booking? Booking { get; set; }
}
