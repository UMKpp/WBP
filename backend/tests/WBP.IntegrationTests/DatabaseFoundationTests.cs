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
    private const string InitialMigrationId = "20261212095736_InitialDatabase";
    private const int SqliteCheckConstraint = 275;
    private const int SqliteForeignKeyConstraint = 787;
    private const int SqlitePrimaryKeyConstraint = 1555;
    private const int SqliteTriggerConstraint = 1811;
    private const int SqliteUniqueConstraint = 2067;
    private const string BookingOverlapMessage = "Booking overlaps";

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
    public async Task InitialMigrationCreatesDemoCatalogAndPolicy()
    {
        await using var database = OpenDatabase();

        var appliedMigrations = await database.Database.GetAppliedMigrationsAsync();
        var policy = await database.Policies.SingleAsync();

        Assert.Contains(InitialMigrationId, appliedMigrations);
        Assert.AreEqual(240, policy.MaximumRoomBookingDurationInMinutes);
        Assert.AreEqual(480, policy.MaximumDeskBookingDurationInMinutes);
        Assert.AreEqual(30, policy.MaximumDaysAheadToBook);
        Assert.AreEqual(5, policy.MaximumActiveBookings);
        Assert.AreEqual(10, policy.ApprovalCapacityThreshold);
        Assert.AreEqual(4, policy.MaximumWeeklyRecurrenceOccurrences);
        CollectionAssert.AreEquivalent(new[] { "Colombo", "Kandy" }, await database.Offices.Select(office => office.Name).ToArrayAsync());
        Assert.AreEqual(3, await database.Floors.CountAsync());
        Assert.AreEqual(3, await database.Resources.CountAsync(resource => resource.Type == ResourceType.Room));
        Assert.AreEqual(3, await database.Resources.CountAsync(resource => resource.Type == ResourceType.Desk));
        Assert.AreEqual(3, await database.Amenities.CountAsync());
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
        var sessions = new RefreshSessions(database);

        var policy = await database.Policies.SingleAsync();
        await DemoUserSeed.SeedAsync(database, users, roles, sessions, configuration);
        policy.MaximumActiveBookings = 6;
        await database.SaveChangesAsync();

        await database.Database.MigrateAsync();
        await DemoUserSeed.SeedAsync(database, users, roles, sessions, new ConfigurationManager());
        database.ChangeTracker.Clear();

        Assert.AreEqual(4, await database.Users.CountAsync());
        Assert.HasCount(1, await users.GetUsersInRoleAsync("Admin"));
        var manager = (await users.GetUsersInRoleAsync("Manager")).Single();
        Assert.AreEqual("man111@wbp.com", manager.Email);
        Assert.AreEqual("Kalpani Rajapaksha", manager.FullName);
        Assert.HasCount(2, await users.GetUsersInRoleAsync("Employee"));
        Assert.IsTrue(await users.CheckPasswordAsync(manager, password));
        var team = await database.Teams.SingleAsync();
        Assert.AreEqual(manager.Id, team.ManagerId);
        Assert.AreEqual(team.Id, manager.TeamId);
        Assert.AreEqual(6, (await database.Policies.SingleAsync()).MaximumActiveBookings);
    }

    [TestMethod]
    public async Task FloorRequiresExistingOffice()
    {
        await using var database = OpenDatabase();
        database.Floors.Add(new Floor { OfficeId = Guid.NewGuid(), FloorNumber = 99 });

        await AssertSaveFailsAsync(database, SqliteForeignKeyConstraint);
    }

    [TestMethod]
    public async Task FloorNumberMustBeUniqueWithinOffice()
    {
        await using var database = OpenDatabase();
        var floor = await database.Floors.FirstAsync();
        database.Floors.Add(new Floor { OfficeId = floor.OfficeId, FloorNumber = floor.FloorNumber });

        await AssertSaveFailsAsync(database, SqliteUniqueConstraint);
    }

    [TestMethod]
    public async Task ResourceCannotHaveTheSameAmenityTwice()
    {
        await using var database = OpenDatabase();
        var existingLink = await database.ResourceAmenities.AsNoTracking().FirstAsync();
        database.ResourceAmenities.Add(existingLink);

        await AssertSaveFailsAsync(database, SqlitePrimaryKeyConstraint);
        Assert.AreEqual(3, await database.ResourceAmenities.CountAsync());
    }

    [TestMethod]
    public async Task BookedResourceCannotBeDeleted()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        database.ChangeTracker.Clear();
        var resource = await database.Resources.SingleAsync(resource => resource.Id == booking.ResourceId);
        database.Resources.Remove(resource);

        await AssertSaveFailsAsync(database, SqliteTriggerConstraint);
    }

    [TestMethod]
    public async Task DeletingBookingClearsNotificationBookingLink()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        database.Notifications.Add(new Notification
        {
            BookingId = booking.Id,
            UserId = booking.UserId,
            Message = "Booking created",
            CreatedAtUtc = BookingDate
        });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();
        database.Bookings.Remove(await database.Bookings.SingleAsync());

        await database.SaveChangesAsync();

        Assert.IsNull((await database.Notifications.SingleAsync()).BookingId);
    }

    [TestMethod]
    public async Task BookingStartTimeRoundTripsAsUtc()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);

        var storedBooking = await database.Bookings.AsNoTracking().SingleAsync();

        Assert.AreEqual(booking.StartTimeUtc.Ticks, storedBooking.StartTimeUtc.Ticks);
        Assert.AreEqual(DateTimeKind.Utc, storedBooking.StartTimeUtc.Kind);
    }

    [TestMethod]
    [DataRow(60, 60)]
    [DataRow(90, 60)]
    public async Task BookingEndMustBeAfterStart(int startMinute, int endMinute)
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        database.Bookings.Add(NewBooking(existingBooking, startMinute, endMinute));

        await AssertSaveFailsAsync(database, SqliteCheckConstraint);
    }

    [TestMethod]
    public async Task ApprovedBookingCannotOverlapPendingBooking()
    {
        await using var database = OpenDatabase();
        var pendingBooking = await CreateBookingAsync(database);
        database.Bookings.Add(NewBooking(pendingBooking, 30, 90, BookingStatus.Approved));

        await AssertSaveFailsAsync(database, SqliteTriggerConstraint, BookingOverlapMessage);
    }

    [TestMethod]
    public async Task BackToBackBookingsAreAllowed()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        var earlierBooking = NewBooking(existingBooking, -60, 0);
        var laterBooking = NewBooking(existingBooking, 60, 120);
        database.Bookings.AddRange(earlierBooking, laterBooking);

        await database.SaveChangesAsync();

        Assert.AreEqual(3, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task CancelledBookingCanOverlapAnotherBooking()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        database.Bookings.Add(NewBooking(existingBooking, 30, 90, BookingStatus.Cancelled));

        await database.SaveChangesAsync();

        Assert.AreEqual(2, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task BookingsOnDifferentResourcesCanOverlap()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        var otherResource = await database.Resources.FirstAsync(resource => resource.Id != existingBooking.ResourceId);
        var otherBooking = NewBooking(existingBooking, 0, 60);
        otherBooking.ResourceId = otherResource.Id;
        database.Bookings.Add(otherBooking);

        await database.SaveChangesAsync();

        Assert.AreEqual(2, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task UpdatedBookingCanOverlapItsOwnOriginalTimeSlot()
    {
        await using var database = OpenDatabase();
        var booking = await CreateBookingAsync(database);
        var updatedStartTime = BookingDate.AddMinutes(5);
        booking.Status = BookingStatus.Approved;
        booking.StartTimeUtc = updatedStartTime;

        await database.SaveChangesAsync();

        var storedBooking = await database.Bookings.AsNoTracking().SingleAsync();
        Assert.AreEqual(BookingStatus.Approved, storedBooking.Status);
        Assert.AreEqual(updatedStartTime, storedBooking.StartTimeUtc);
    }

    [TestMethod]
    public async Task ChangingBookingTimeCannotCreateOverlap()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        existingBooking.Status = BookingStatus.Approved;
        var laterBooking = NewBooking(existingBooking, 60, 120);
        database.Bookings.Add(laterBooking);
        await database.SaveChangesAsync();

        laterBooking.StartTimeUtc = BookingDate.AddMinutes(59);

        await AssertSaveFailsAsync(database, SqliteTriggerConstraint, BookingOverlapMessage);
    }

    [TestMethod]
    public async Task ApprovingCancelledBookingCannotCreateOverlap()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        var cancelledBooking = NewBooking(existingBooking, 30, 90, BookingStatus.Cancelled);
        database.Bookings.Add(cancelledBooking);
        await database.SaveChangesAsync();

        cancelledBooking.Status = BookingStatus.Approved;

        await AssertSaveFailsAsync(database, SqliteTriggerConstraint, BookingOverlapMessage);
    }

    [TestMethod]
    public async Task ChangingBookedResourceCannotCreateOverlap()
    {
        await using var database = OpenDatabase();
        var existingBooking = await CreateBookingAsync(database);
        var otherResource = await database.Resources.FirstAsync(resource => resource.Id != existingBooking.ResourceId);
        var otherBooking = NewBooking(existingBooking, 30, 90);
        otherBooking.ResourceId = otherResource.Id;
        database.Bookings.Add(otherBooking);
        await database.SaveChangesAsync();

        otherBooking.ResourceId = existingBooking.ResourceId;

        await AssertSaveFailsAsync(database, SqliteTriggerConstraint, BookingOverlapMessage);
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
            && sqlite.SqliteExtendedErrorCode == SqliteTriggerConstraint
            && sqlite.Message.Contains(BookingOverlapMessage, StringComparison.Ordinal))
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

    private static async Task AssertSaveFailsAsync(ApplicationDbContext database, int expectedSqliteErrorCode, string? message = null)
    {
        var exception = await Assert.ThrowsExactlyAsync<DbUpdateException>(() => database.SaveChangesAsync());
        var sqlite = (SqliteException)exception.InnerException!;
        Assert.AreEqual(expectedSqliteErrorCode, sqlite.SqliteExtendedErrorCode);
        if (message is not null)
        {
            StringAssert.Contains(sqlite.Message, message);
        }
    }
}
