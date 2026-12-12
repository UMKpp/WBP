using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Identity;

namespace WBP.Infrastructure.Persistence;

internal static class DatabaseModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<ApplicationUser>().HasOne(user => user.Team).WithMany()
            .HasForeignKey(user => user.TeamId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Team>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(team => team.ManagerId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Team>().HasIndex(team => team.Name).IsUnique();
        builder.Entity<Office>().HasIndex(office => office.Name).IsUnique();
        builder.Entity<Floor>().HasIndex(floor => new { floor.OfficeId, floor.FloorNumber }).IsUnique();
        builder.Entity<Floor>().HasOne(floor => floor.Office).WithMany(office => office.Floors)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Resource>().HasIndex(resource => new { resource.FloorId, resource.Name }).IsUnique();
        builder.Entity<Resource>().HasOne(resource => resource.Floor).WithMany(floor => floor.Resources)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Resource>().ToTable(table =>
            table.HasCheckConstraint("CK_Resources_TypeAndCapacity", "\"Type\" IN (1, 2) AND \"Capacity\" > 0"));
        builder.Entity<Amenity>().HasIndex(amenity => amenity.Name).IsUnique();
        builder.Entity<ResourceAmenity>().HasKey(link => new { link.ResourceId, link.AmenityId });
        builder.Entity<ResourceAmenity>().HasOne(link => link.Resource).WithMany(resource => resource.ResourceAmenities)
            .HasForeignKey(link => link.ResourceId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<ResourceAmenity>().HasOne(link => link.Amenity).WithMany(amenity => amenity.ResourceAmenities)
            .HasForeignKey(link => link.AmenityId).OnDelete(DeleteBehavior.Cascade);

        var bookings = builder.Entity<Booking>();
        bookings.HasOne<ApplicationUser>().WithMany().HasForeignKey(booking => booking.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        bookings.HasOne(booking => booking.Resource).WithMany(resource => resource.Bookings)
            .OnDelete(DeleteBehavior.Restrict);
        bookings.HasOne(booking => booking.Recurrence).WithMany(recurrence => recurrence.Bookings)
            .OnDelete(DeleteBehavior.Restrict);
        bookings.HasIndex(booking => new { booking.ResourceId, booking.Status, booking.StartTimeUtc });
        bookings.HasIndex(booking => new { booking.UserId, booking.Status });
        bookings.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Bookings_TimeRange",
                """
                typeof("StartTimeUtc") = 'integer' AND typeof("EndTimeUtc") = 'integer'
                AND "StartTimeUtc" >= 0 AND "EndTimeUtc" <= 3155378975999999999
                AND "StartTimeUtc" < "EndTimeUtc"
                """);
            table.HasCheckConstraint("CK_Bookings_Status", "\"Status\" IN (1, 2, 3, 4, 5)");
        });

        builder.Entity<BookingRecurrence>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(recurrence => recurrence.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BookingRecurrence>().ToTable(table =>
            table.HasCheckConstraint("CK_BookingRecurrences_Weekly",
                "\"Frequency\" = 'Weekly' AND \"OccurrenceCount\" BETWEEN 1 AND " + BookingRecurrence.MaximumOccurrences));

        builder.Entity<BookingAuditLog>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(log => log.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BookingAuditLog>().HasOne(log => log.Booking).WithMany(booking => booking.AuditLogs)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Notification>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Notification>().HasOne(notification => notification.Booking)
            .WithMany(booking => booking.Notifications).OnDelete(DeleteBehavior.SetNull);

        builder.Entity<RefreshToken>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<RefreshToken>().HasOne(token => token.ReplacedByToken).WithMany()
            .HasForeignKey(token => token.ReplacedByTokenId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<RefreshToken>().HasIndex(token => token.TokenHash).IsUnique();

        builder.Entity<Policy>().ToTable(table => table.HasCheckConstraint("CK_Policies_Limits",
            """
            "MaximumRoomBookingDurationInMinutes" > 0 AND "MaximumDeskBookingDurationInMinutes" > 0
            AND "MaximumDaysAheadToBook" > 0 AND "MaximumActiveBookings" > 0
            AND "ApprovalCapacityThreshold" >= 0
            AND "MaximumWeeklyRecurrenceOccurrences" BETWEEN 1 AND 4
            """));
    }
}
