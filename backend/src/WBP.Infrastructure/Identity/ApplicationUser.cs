using Microsoft.AspNetCore.Identity;
using WBP.Domain.Entities;

namespace WBP.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string FullName { get; set; }
    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }
}
