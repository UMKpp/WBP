using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

[TestClass]
public class DatabaseFoundationTests
{
    private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"wbp-{Guid.NewGuid():N}.db");
    private static readonly DateTime BookingDate = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
    private string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        ForeignKeys = true,
        Pooling = false
    }.ToString();

    [TestInitialize]
    public async Task ApplyMigration()
    {
        await using var database = OpenDatabase();
        await database.Database.MigrateAsync();
    }

    [TestCleanup]
    public void RemoveDatabase()
    {
        File.Delete(databasePath);
        File.Delete(databasePath + "-wal");
        File.Delete(databasePath + "-shm");
    }

    [TestMethod]
    public async Task MigrationAndDemoSeedCanRunTwiceWithoutResettingData()
    {
        var configuration = new ConfigurationManager();
        configuration["ConnectionStrings:DefaultConnection"] = ConnectionString;
        var password = $"Aa1!{Guid.NewGuid():N}";
        foreach (var account in new[] { "Admin", "Manager", "Employee1", "Employee2" })
        {
            configuration[$"DemoUsers:{account}:Password"] = password;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPersistence(configuration, Path.GetTempPath());
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        Assert.HasCount(1, await database.Database.GetAppliedMigrationsAsync());
        var policy = await database.Policies.SingleAsync();
        Assert.AreEqual(240, policy.MaximumRoomBookingDurationInMinutes);
        Assert.AreEqual(480, policy.MaximumDeskBookingDurationInMinutes);
        Assert.AreEqual(30, policy.MaximumDaysAheadToBook);
        Assert.AreEqual(5, policy.MaximumActiveBookings);
        Assert.AreEqual(10, policy.ApprovalCapacityThreshold);
        Assert.AreEqual(4, policy.MaximumWeeklyRecurrenceOccurrences);

        await DemoUserSeed.SeedAsync(database, users, roles, configuration);
        policy.MaximumActiveBookings = 6;
        await database.SaveChangesAsync();
        await database.Database.MigrateAsync();
        await DemoUserSeed.SeedAsync(database, users, roles, new ConfigurationManager());
        database.ChangeTracker.Clear();

        Assert.AreEqual(4, await database.Users.CountAsync());
        Assert.HasCount(1, await users.GetUsersInRoleAsync("Admin"));
        var manager = (await users.GetUsersInRoleAsync("Manager")).Single();
        Assert.HasCount(2, await users.GetUsersInRoleAsync("Employee"));
        Assert.IsTrue(await users.CheckPasswordAsync(manager, password));
        var team = await database.Teams.SingleAsync();
        Assert.AreEqual(manager.Id, team.ManagerId);
        Assert.AreEqual(team.Id, manager.TeamId);
        CollectionAssert.AreEquivalent(new[] { "Colombo", "Kandy" }, await database.Offices.Select(office => office.Name).ToArrayAsync());
        Assert.AreEqual(3, await database.Floors.CountAsync());
        Assert.AreEqual(3, await database.Resources.CountAsync(resource => resource.Type == ResourceType.Room));
        Assert.AreEqual(3, await database.Resources.CountAsync(resource => resource.Type == ResourceType.Desk));
        Assert.AreEqual(3, await database.Amenities.CountAsync());
        Assert.AreEqual(6, (await database.Policies.SingleAsync()).MaximumActiveBookings);
    }

    [TestMethod]
    public async Task EnforcesForeignKeysUniqueFloorNumbersAndCompositeAmenityKey()
    {
        await using var database = OpenDatabase();
        database.Floors.Add(new Floor { OfficeId = Guid.NewGuid(), FloorNumber = 99 });
        await AssertConstraintAsync(database, 787);

        var floor = await database.Floors.FirstAsync();
        database.Floors.Add(new Floor { OfficeId = floor.OfficeId, FloorNumber = floor.FloorNumber });
        await AssertConstraintAsync(database, 2067);

        var link = await database.ResourceAmenities.AsNoTracking().FirstAsync();
        database.ResourceAmenities.Add(link);
        await AssertConstraintAsync(database, 1555);
        Assert.HasCount(3, await database.ResourceAmenities.ToListAsync());
    }

    [TestMethod]
    public async Task RestrictsDeletingBookedResourcesAndClearsOptionalNotificationLink()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        var notification = new Notification
        {
            BookingId = booking.Id, UserId = booking.UserId, Message = "Booking created", CreatedAtUtc = BookingDate
        };
        database.Notifications.Add(notification);
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        database.Remove(await database.Resources.FindAsync(booking.ResourceId)
            ?? throw new InvalidOperationException("Seeded resource is missing."));
        await AssertConstraintAsync(database, 1811);

        database.Remove(await database.Bookings.SingleAsync());
        await database.SaveChangesAsync();
        Assert.IsNull((await database.Notifications.SingleAsync()).BookingId);
    }

    [TestMethod]
    public async Task ValidatesTimeRangeAndRoundTripsUtcTicks()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        var storedBooking = await database.Bookings.AsNoTracking().SingleAsync();
        Assert.AreEqual(booking.StartTimeUtc.Ticks, storedBooking.StartTimeUtc.Ticks);
        Assert.AreEqual(DateTimeKind.Utc, storedBooking.StartTimeUtc.Kind);

        database.Bookings.Add(NewBooking(booking, 60, 60));
        await AssertConstraintAsync(database, 275);
        database.Bookings.Add(NewBooking(booking, 90, 60));
        await AssertConstraintAsync(database, 275);
    }

    [TestMethod]
    public async Task InsertTriggerRejectsOverlapAndAllowsBackToBackAndInactiveBookings()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        database.Bookings.Add(NewBooking(booking, 30, 90, BookingStatus.Approved));
        await AssertConstraintAsync(database, 1811, "Booking overlaps");

        var otherResourceId = await database.Resources.Where(resource => resource.Id != booking.ResourceId)
            .Select(resource => resource.Id).FirstAsync();
        var otherResourceBooking = NewBooking(booking, 0, 60);
        otherResourceBooking.ResourceId = otherResourceId;
        database.Bookings.AddRange(NewBooking(booking, 60, 120), NewBooking(booking, -60, 0),
            NewBooking(booking, 30, 90, BookingStatus.Cancelled), otherResourceBooking);
        await database.SaveChangesAsync();
        Assert.AreEqual(5, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task UpdateTriggerExcludesCurrentBookingAndChecksTimeResourceAndStatusChanges()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        booking.Status = BookingStatus.Approved;
        booking.StartTimeUtc = BookingDate.AddMinutes(5);
        await database.SaveChangesAsync();

        var next = NewBooking(booking, 60, 120);
        var cancelled = NewBooking(booking, 30, 90, BookingStatus.Cancelled);
        var otherResourceId = await database.Resources.Where(resource => resource.Id != booking.ResourceId)
            .Select(resource => resource.Id).FirstAsync();
        var otherResourceBooking = NewBooking(booking, 30, 90);
        otherResourceBooking.ResourceId = otherResourceId;
        database.Bookings.AddRange(next, cancelled, otherResourceBooking);
        await database.SaveChangesAsync();

        next.StartTimeUtc = BookingDate.AddMinutes(59);
        await AssertConstraintAsync(database, 1811, "Booking overlaps");

        (await database.Bookings.FindAsync(cancelled.Id))!.Status = BookingStatus.Approved;
        await AssertConstraintAsync(database, 1811, "Booking overlaps");

        (await database.Bookings.FindAsync(otherResourceBooking.Id))!.ResourceId = booking.ResourceId;
        await AssertConstraintAsync(database, 1811, "Booking overlaps");
    }

    [TestMethod]
    public async Task ConcurrentConflictingReservationsHaveOneWinner()
    {
        await using var database = OpenDatabase();
        var reference = await CreateBookingAsync(database);
        var startWrites = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstWrite = Task.Run(() => TryReserveAsync(startWrites.Task, reference, 60, 120));
        var secondWrite = Task.Run(() => TryReserveAsync(startWrites.Task, reference, 90, 150));

        startWrites.SetResult();
        var results = await Task.WhenAll(firstWrite, secondWrite);

        CollectionAssert.AreEquivalent(new[] { true, false }, results);
        Assert.AreEqual(2, await database.Bookings.CountAsync());
    }

    private async Task<bool> TryReserveAsync(Task startWrites, Booking reference, int startMinute, int endMinute)
    {
        await startWrites;
        await using var database = OpenDatabase();
        database.Bookings.Add(NewBooking(reference, startMinute, endMinute));
        try
        {
            await database.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException sqlite
            && sqlite.SqliteExtendedErrorCode == 1811 && sqlite.Message.Contains("Booking overlaps", StringComparison.Ordinal))
        {
            return false;
        }
    }

    private ApplicationDbContext OpenDatabase() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(ConnectionString).Options);

    private static async Task<Booking> CreateBookingAsync(ApplicationDbContext database)
    {
        var user = new ApplicationUser { FullName = "Integration Test User" };
        database.Users.Add(user);
        var resourceId = await database.Resources.Select(resource => resource.Id).FirstAsync();
        var booking = new Booking
        {
            UserId = user.Id, ResourceId = resourceId, Status = BookingStatus.Pending,
            StartTimeUtc = BookingDate, EndTimeUtc = BookingDate.AddHours(1)
        };
        database.Bookings.Add(booking);
        await database.SaveChangesAsync();
        return booking;
    }

    private static Booking NewBooking(Booking reference, int startMinute, int endMinute,
        BookingStatus status = BookingStatus.Pending) => new()
    {
        UserId = reference.UserId, ResourceId = reference.ResourceId, Status = status,
        StartTimeUtc = BookingDate.AddMinutes(startMinute), EndTimeUtc = BookingDate.AddMinutes(endMinute)
    };

    private static async Task AssertConstraintAsync(ApplicationDbContext database, int errorCode, string? message = null)
    {
        var exception = await Assert.ThrowsExactlyAsync<DbUpdateException>(() => database.SaveChangesAsync());
        var sqlite = (SqliteException)exception.InnerException!;
        Assert.AreEqual(errorCode, sqlite.SqliteExtendedErrorCode);
        if (message is not null)
        {
            StringAssert.Contains(sqlite.Message, message);
        }

        database.ChangeTracker.Clear();
    }
}
