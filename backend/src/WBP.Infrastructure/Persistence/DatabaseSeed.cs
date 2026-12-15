using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Infrastructure.Persistence;

public static class DatabaseSeed
{
    internal static readonly Guid DevelopmentTeamId = Guid.Parse("ae074e54-db72-468d-b306-35c7b42b3f01");

    public static async Task SeedDemoDesksAsync(ApplicationDbContext database)
    {
        var offices = new[]
        {
            (Id: Guid.Parse("640bea14-4ffd-409a-8499-000000000001"), Code: "COL"),
            (Id: Guid.Parse("640bea14-4ffd-409a-8499-000000000002"), Code: "KAN")
        };

        await using var transaction = await database.Database.BeginTransactionAsync();
        var monitorId = await database.Amenities.Where(amenity => amenity.Name == "Monitor")
            .Select(amenity => amenity.Id).SingleAsync();
        var resourcesWithMonitor = (await database.ResourceAmenities.Where(link => link.AmenityId == monitorId)
            .Select(link => link.ResourceId).ToListAsync()).ToHashSet();

        foreach (var office in offices)
        {
            if (!await database.Offices.AnyAsync(current => current.Id == office.Id))
            {
                throw new InvalidOperationException($"The demo office for {office.Code} is missing.");
            }

            for (var floorNumber = 1; floorNumber <= 2; floorNumber++)
            {
                var floor = await database.Floors.SingleOrDefaultAsync(current =>
                    current.OfficeId == office.Id && current.FloorNumber == floorNumber);
                if (floor is null)
                {
                    floor = new Floor { Id = Guid.NewGuid(), OfficeId = office.Id, FloorNumber = floorNumber };
                    database.Floors.Add(floor);
                }

                var resources = await database.Resources.Where(resource => resource.FloorId == floor.Id)
                    .OrderBy(resource => resource.Name).ThenBy(resource => resource.Id).ToListAsync();
                var desks = resources.Where(resource => resource.Type == ResourceType.Desk).ToList();
                var names = Enumerable.Range(1, 5).Select(number => $"{office.Code}{floorNumber}F{number:D2}").ToArray();
                if (desks.Count > names.Length || resources.Any(resource =>
                    resource.Type != ResourceType.Desk && names.Contains(resource.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException($"Desk names or existing desk count conflict on {office.Code} floor {floorNumber}.");
                }

                var unmatchedDesks = new Queue<Resource>(desks.Where(desk =>
                    !names.Contains(desk.Name, StringComparer.OrdinalIgnoreCase)));
                foreach (var name in names)
                {
                    var matches = desks.Where(desk => string.Equals(desk.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count > 1)
                    {
                        throw new InvalidOperationException($"Multiple existing desks use the name {name}.");
                    }

                    var desk = matches.SingleOrDefault();
                    if (desk is null && !unmatchedDesks.TryDequeue(out desk))
                    {
                        desk = new Resource { Id = Guid.NewGuid(), FloorId = floor.Id, Name = name, Type = ResourceType.Desk };
                        database.Resources.Add(desk);
                    }

                    desk.Name = name;
                    desk.Capacity = 1;
                    desk.IsActive = true;

                    if (resourcesWithMonitor.Add(desk.Id))
                    {
                        database.ResourceAmenities.Add(new ResourceAmenity { ResourceId = desk.Id, AmenityId = monitorId });
                    }
                }
            }
        }

        await database.SaveChangesAsync();
        await transaction.CommitAsync();
    }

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
