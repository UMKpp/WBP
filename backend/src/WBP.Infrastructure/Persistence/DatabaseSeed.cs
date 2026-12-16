using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Infrastructure.Persistence;

public static class DatabaseSeed
{
    public static readonly Guid DevelopmentTeamId = Guid.Parse("ae074e54-db72-468d-b306-35c7b42b3f01");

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
                var names = new string[5];
                for (var deskNumber = 0; deskNumber < names.Length; deskNumber++)
                {
                    names[deskNumber] = $"{office.Code}{floorNumber}F{deskNumber + 1:D2}";
                }

                var namedDesks = new Resource?[names.Length];
                var unmatchedDesks = new List<Resource>();
                foreach (var resource in resources)
                {
                    var nameIndex = Array.FindIndex(names, name => string.Equals(resource.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (nameIndex < 0)
                    {
                        if (resource.Type == ResourceType.Desk)
                        {
                            unmatchedDesks.Add(resource);
                        }
                        continue;
                    }

                    if (resource.Type != ResourceType.Desk || namedDesks[nameIndex] is not null)
                    {
                        throw new InvalidOperationException($"More than one resource uses the desk name {resource.Name}, or it belongs to a room.");
                    }
                    namedDesks[nameIndex] = resource;
                }

                if (unmatchedDesks.Count > namedDesks.Count(desk => desk is null))
                {
                    throw new InvalidOperationException($"Too many desks exist on {office.Code} floor {floorNumber}.");
                }

                var nextUnmatchedDesk = 0;
                for (var nameIndex = 0; nameIndex < names.Length; nameIndex++)
                {
                    var name = names[nameIndex];
                    var desk = namedDesks[nameIndex];
                    if (desk is null && nextUnmatchedDesk < unmatchedDesks.Count)
                    {
                        desk = unmatchedDesks[nextUnmatchedDesk++];
                    }
                    if (desk is null)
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

        var kandySecondFloor = new Floor { Id = Guid.Parse("a6f6c663-546f-445c-9d36-e883a720ac06"), OfficeId = kandy.Id, FloorNumber = 2 };

        builder.Entity<Team>().HasData(new Team { Id = DevelopmentTeamId, Name = "Development" });
        builder.Entity<Office>().HasData(colombo, kandy);
        builder.Entity<Floor>().HasData(colomboFirstFloor, colomboSecondFloor, kandyFirstFloor, kandySecondFloor);

        Resource[] rooms =
        [
            new() { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000008"), FloorId = colomboFirstFloor.Id, Name = "Jupiter", Type = ResourceType.Room, Capacity = 6, IsActive = true },
            new() { Id = Guid.Parse("7494ed94-300d-4ac7-b5ed-6ac26e5fa881"), FloorId = colomboFirstFloor.Id, Name = "Satellite", Type = ResourceType.Room, Capacity = 8, IsActive = true },
            new() { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000007"), FloorId = kandyFirstFloor.Id, Name = "Satern", Type = ResourceType.Room, Capacity = 8, IsActive = true },
            new() { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000006"), FloorId = kandySecondFloor.Id, Name = "Pluto", Type = ResourceType.Room, Capacity = 12, IsActive = true }
        ];
        var colomboFirstFloorDesk = new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000009"), FloorId = colomboFirstFloor.Id, Name = "COL1F01", Type = ResourceType.Desk, Capacity = 1, IsActive = true };
        builder.Entity<Resource>().HasData(rooms);
        builder.Entity<Resource>().HasData(
            colomboFirstFloorDesk,
            new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000010"), FloorId = colomboSecondFloor.Id, Name = "COL2F01", Type = ResourceType.Desk, Capacity = 1, IsActive = true },
            new Resource { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000011"), FloorId = kandyFirstFloor.Id, Name = "KAN1F01", Type = ResourceType.Desk, Capacity = 1, IsActive = true });

        var projector = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000012"), Name = "Projector" };
        var whiteboard = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000013"), Name = "Whiteboard" };
        var monitor = new Amenity { Id = Guid.Parse("640bea14-4ffd-409a-8499-000000000014"), Name = "Monitor" };
        builder.Entity<Amenity>().HasData(projector, whiteboard, monitor);
        foreach (var room in rooms)
        {
            builder.Entity<ResourceAmenity>().HasData(
                new ResourceAmenity { ResourceId = room.Id, AmenityId = projector.Id },
                new ResourceAmenity { ResourceId = room.Id, AmenityId = whiteboard.Id });
        }
        builder.Entity<ResourceAmenity>().HasData(new ResourceAmenity { ResourceId = colomboFirstFloorDesk.Id, AmenityId = monitor.Id });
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
