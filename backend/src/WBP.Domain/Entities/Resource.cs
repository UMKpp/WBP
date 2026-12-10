using WBP.Domain.Enums;

namespace WBP.Domain.Entities;

public class Resource
{
    public Guid Id { get; set; }
    public Guid FloorId { get; set; }
    public required string Name { get; set; }
    public ResourceType Type { get; set; }
    public int Capacity { get; set; }
    public bool IsActive { get; set; }

    public Floor Floor { get; set; } = null!;
    public ICollection<ResourceAmenity> ResourceAmenities { get; } = new List<ResourceAmenity>();
    public ICollection<Booking> Bookings { get; } = new List<Booking>();
}
