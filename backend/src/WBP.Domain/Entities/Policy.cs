namespace WBP.Domain.Entities;

public class Policy
{
    public Guid Id { get; set; }

    /// <summary>The maximum room booking duration in minutes.</summary>
    public int MaxRoomDuration { get; set; }

    /// <summary>The maximum desk booking duration in minutes.</summary>
    public int MaxDeskDuration { get; set; }
    public int MaxAdvanceDays { get; set; }
    public int MaxActiveBookings { get; set; }
    public int ApprovalCapacityThreshold { get; set; }
}
