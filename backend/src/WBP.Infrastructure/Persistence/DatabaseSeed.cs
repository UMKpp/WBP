using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Infrastructure.Persistence;

internal static class DatabaseSeed
{
    internal static readonly Guid DevelopmentTeamId = Guid.Parse("ae074e54-db72-468d-b306-35c7b42b3f01");

    public static void Configure(ModelBuilder builder)
    {
        var colombo = new Office { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000001"), Name = "Colombo", Location = "Colombo" };
        var kandy = new Office { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000002"), Name = "Kandy", Location = "Kandy" };
        var colomboFirstFloor = new Floor { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000003"), OfficeId = colombo.Id, FloorNumber = 1 };
        var colomboSecondFloor = new Floor { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000004"), OfficeId = colombo.Id, FloorNumber = 2 };
        var kandyFirstFloor = new Floor { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000005"), OfficeId = kandy.Id, FloorNumber = 1 };

        builder.Entity<Team>().HasData(new Team { Id = DevelopmentTeamId, Name = "Development" });
        builder.Entity<Office>().HasData(colombo, kandy);
        builder.Entity<Floor>().HasData(colomboFirstFloor, colomboSecondFloor, kandyFirstFloor);
        var lotusMeetingRoom = new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000006"), FloorId = colomboFirstFloor.Id, Name = "Lotus", Type = ResourceType.Room, Capacity = 12, IsActive = true };
        var orchidMeetingRoom = new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000007"), FloorId = colomboSecondFloor.Id, Name = "Orchid", Type = ResourceType.Room, Capacity = 8, IsActive = true };
        var colomboFirstFloorHotDesk = new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000009"), FloorId = colomboFirstFloor.Id, Name = "Hot Desk 1", Type = ResourceType.Desk, Capacity = 1, IsActive = true };
        builder.Entity<Resource>().HasData(
            lotusMeetingRoom,
            orchidMeetingRoom,
            new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000008"), FloorId = kandyFirstFloor.Id, Name = "Jasmine", Type = ResourceType.Room, Capacity = 6, IsActive = true },
            colomboFirstFloorHotDesk,
            new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000010"), FloorId = colomboSecondFloor.Id, Name = "Hot Desk 2", Type = ResourceType.Desk, Capacity = 1, IsActive = true },
            new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000011"), FloorId = kandyFirstFloor.Id, Name = "Hot Desk 3", Type = ResourceType.Desk, Capacity = 1, IsActive = true });

        var projector = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000012"), Name = "Projector" };
        var whiteboard = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000013"), Name = "Whiteboard" };
        var monitor = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000014"), Name = "Monitor" };
        builder.Entity<Amenity>().HasData(projector, whiteboard, monitor);
        builder.Entity<ResourceAmenity>().HasData(
            new ResourceAmenity { ResourceId = lotusMeetingRoom.Id, AmenityId = projector.Id },
            new ResourceAmenity { ResourceId = orchidMeetingRoom.Id, AmenityId = whiteboard.Id },
            new ResourceAmenity { ResourceId = colomboFirstFloorHotDesk.Id, AmenityId = monitor.Id });
        builder.Entity<Policy>().HasData(new Policy
        {
            Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000015"),
            MaximumRoomBookingDurationInMinutes = 240,
            MaximumDeskBookingDurationInMinutes = 480,
            MaximumDaysAheadToBook = 30,
            MaximumActiveBookings = 5,
            ApprovalCapacityThreshold = 10,
            MaximumWeeklyRecurrenceOccurrences = 4
        });
    }
}
