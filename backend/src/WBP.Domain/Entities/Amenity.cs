namespace WBP.Domain.Entities;

public class Amenity
{
    public Guid Id { get; set; }
    public required string Name { get; set; }

    public ICollection<ResourceAmenity> ResourceAmenities { get; } = new List<ResourceAmenity>();
}
