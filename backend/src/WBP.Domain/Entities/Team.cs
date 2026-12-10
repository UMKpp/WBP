namespace WBP.Domain.Entities;

public class Team
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public Guid? ManagerId { get; set; }
}
