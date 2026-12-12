using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Infrastructure.Identity;

namespace WBP.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Office> Offices => Set<Office>();
    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<Amenity> Amenities => Set<Amenity>();
    public DbSet<ResourceAmenity> ResourceAmenities => Set<ResourceAmenity>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingRecurrence> BookingRecurrences => Set<BookingRecurrence>();
    public DbSet<BookingAuditLog> BookingAuditLogs => Set<BookingAuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        DatabaseModel.Configure(builder);
        DatabaseSeed.Configure(builder);

        builder.Entity<ResourceAmenity>()
            .HasKey(resourceAmenity => new { resourceAmenity.ResourceId, resourceAmenity.AmenityId });
    }
}
