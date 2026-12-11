namespace WBP.Domain.Entities;

public class BookingRecurrence
{
    public const int MaximumOccurrences = 4;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Frequency { get; set; } = "Weekly";
    public int OccurrenceCount { get; set; }

    public ICollection<Booking> Bookings { get; } = new List<Booking>();
}
