namespace WBP.Domain.Entities;

public class Policy
{
    public Guid Id { get; set; }

    /// <summary>The maximum room booking duration in minutes.</summary>
    public int MaximumRoomBookingDurationInMinutes { get; set; }

    /// <summary>The maximum desk booking duration in minutes.</summary>
    public int MaximumDeskBookingDurationInMinutes { get; set; }
    public int MaximumDaysAheadToBook { get; set; }
    public int MaximumActiveBookings { get; set; }
    public int ApprovalCapacityThreshold { get; set; }
    public int MaximumWeeklyRecurrenceOccurrences { get; set; }
}
