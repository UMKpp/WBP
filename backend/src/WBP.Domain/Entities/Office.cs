namespace WBP.Domain.Entities;

public class Office
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Location { get; set; }

    public ICollection<Floor> Floors { get; } = new List<Floor>();
}
