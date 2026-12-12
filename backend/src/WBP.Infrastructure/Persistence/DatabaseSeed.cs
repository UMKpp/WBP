using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Infrastructure.Persistence;

internal static class DatabaseSeed
{
    internal static readonly Guid DevelopmentTeamId = Guid.Parse("ae074e54-db72-468d-b306-35c7b42b3f01");

    public static void Configure(ModelBuilder builder)
    {
        var colombo = new Office { Id = SeedId(1), Name = "Colombo", Location = "Colombo" };
        var kandy = new Office { Id = SeedId(2), Name = "Kandy", Location = "Kandy" };
        var colomboFirstFloor = new Floor { Id = SeedId(3), OfficeId = colombo.Id, FloorNumber = 1 };
        var colomboSecondFloor = new Floor { Id = SeedId(4), OfficeId = colombo.Id, FloorNumber = 2 };
        var kandyFirstFloor = new Floor { Id = SeedId(5), OfficeId = kandy.Id, FloorNumber = 1 };

        builder.Entity<Team>().HasData(new Team { Id = DevelopmentTeamId, Name = "Development" });
        builder.Entity<Office>().HasData(colombo, kandy);
        builder.Entity<Floor>().HasData(colomboFirstFloor, colomboSecondFloor, kandyFirstFloor);
        builder.Entity<Resource>().HasData(
            new Resource { Id = SeedId(6), FloorId = colomboFirstFloor.Id, Name = "Lotus", Type = ResourceType.Room, Capacity = 12, IsActive = true },
            new Resource { Id = SeedId(7), FloorId = colomboSecondFloor.Id, Name = "Orchid", Type = ResourceType.Room, Capacity = 8, IsActive = true },
            new Resource { Id = SeedId(8), FloorId = kandyFirstFloor.Id, Name = "Jasmine", Type = ResourceType.Room, Capacity = 6, IsActive = true },
            new Resource { Id = SeedId(9), FloorId = colomboFirstFloor.Id, Name = "Hot Desk 1", Type = ResourceType.Desk, Capacity = 1, IsActive = true },
            new Resource { Id = SeedId(10), FloorId = colomboSecondFloor.Id, Name = "Hot Desk 2", Type = ResourceType.Desk, Capacity = 1, IsActive = true },
            new Resource { Id = SeedId(11), FloorId = kandyFirstFloor.Id, Name = "Hot Desk 3", Type = ResourceType.Desk, Capacity = 1, IsActive = true });

        builder.Entity<Amenity>().HasData(
            new Amenity { Id = SeedId(12), Name = "Projector" },
            new Amenity { Id = SeedId(13), Name = "Whiteboard" },
            new Amenity { Id = SeedId(14), Name = "Monitor" });
        builder.Entity<ResourceAmenity>().HasData(
            new ResourceAmenity { ResourceId = SeedId(6), AmenityId = SeedId(12) },
            new ResourceAmenity { ResourceId = SeedId(7), AmenityId = SeedId(13) },
            new ResourceAmenity { ResourceId = SeedId(9), AmenityId = SeedId(14) });
        builder.Entity<Policy>().HasData(new Policy
        {
            Id = SeedId(15),
            MaximumRoomBookingDurationInMinutes = 240,
            MaximumDeskBookingDurationInMinutes = 480,
            MaximumDaysAheadToBook = 30,
            MaximumActiveBookings = 5,
            ApprovalCapacityThreshold = 10,
            MaximumWeeklyRecurrenceOccurrences = 4
        });
    }

    private static Guid SeedId(int number) => Guid.Parse($"640bea14-4ffd-409a-8499-{number:D12}");
}
