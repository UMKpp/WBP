namespace WBP.Domain.Entities;

public class ResourceAmenity
{
    public Guid ResourceId { get; set; }
    public Guid AmenityId { get; set; }

    public Resource Resource { get; set; } = null!;
    public Amenity Amenity { get; set; } = null!;
}
