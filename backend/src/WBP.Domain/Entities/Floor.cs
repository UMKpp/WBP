namespace WBP.Domain.Entities;

public class Floor
{
    public Guid Id { get; set; }
    public Guid OfficeId { get; set; }
    public int FloorNumber { get; set; }

    public Office Office { get; set; } = null!;
    public ICollection<Resource> Resources { get; } = new List<Resource>();
}
