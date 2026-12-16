using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.Application.Bookings;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Persistence;
using static WBP.IntegrationTests.ApiTestHost;

namespace WBP.IntegrationTests;

[TestClass]
public sealed class BookingIntegrationTests
{
    [TestMethod]
    [DataRow(BookingStatus.Pending, true)]
    [DataRow(BookingStatus.Approved, true)]
    [DataRow(BookingStatus.Cancelled, false)]
    [DataRow(BookingStatus.Rejected, false)]
    [DataRow(BookingStatus.Completed, false)]
    public async Task SqliteTriggers_OnlyPendingAndApprovedBlockOverlaps(BookingStatus existingStatus, bool blocks)
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var user = await host.CreateUserAsync("owner@example.test");
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var desks = await database.Resources.Where(resource => resource.Type == ResourceType.Desk).OrderBy(resource => resource.Name).Take(2).ToListAsync();
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        var existing = NewBooking(user.Id, desks[0].Id, start, existingStatus);
        var consecutive = NewBooking(user.Id, desks[0].Id, start.AddHours(1));
        var otherDesk = NewBooking(user.Id, desks[1].Id, start);
        database.AddRange(existing, consecutive, otherDesk);
        await database.SaveChangesAsync();

        var overlapping = NewBooking(user.Id, desks[0].Id, start.AddMinutes(15));
        if (blocks)
        {
            database.Add(overlapping);
            await AssertOverlapTriggerAsync(database);
            database.Entry(overlapping).State = EntityState.Detached;

            existing.EndTimeUtc = start.AddMinutes(55);
            await database.SaveChangesAsync(); // A booking can overlap its own previous time range.

            consecutive.StartTimeUtc = start.AddMinutes(50);
            await AssertOverlapTriggerAsync(database);
        }
        else
        {
            database.Add(overlapping);
            await AssertOverlapTriggerAsync(database); // This occurrence overlaps the consecutive booking only.
            overlapping.EndTimeUtc = start.AddHours(1);
            await database.SaveChangesAsync();
            Assert.AreEqual(4, await database.Bookings.CountAsync());
        }

        database.ChangeTracker.Clear();
        Assert.AreEqual(start.AddHours(1), (await database.Bookings.FindAsync(consecutive.Id))!.StartTimeUtc);
    }

    [TestMethod]
    public async Task ConcurrentReservations_AllowOnlyOneConflictingBooking()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var first = await host.CreateUserAsync("first@example.test");
        var second = await host.CreateUserAsync("second@example.test");
        using var firstClient = host.CreateApiClient();
        using var secondClient = host.CreateApiClient();
        await LoginAsync(firstClient, first.Email!);
        await LoginAsync(secondClient, second.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var desk = await database.Resources.FirstAsync(resource => resource.Type == ResourceType.Desk);
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        var booking = new SaveBookingRequest(desk.Id, start, start.AddHours(1));

        var responses = await Task.WhenAll(Task.Run(() => firstClient.PostAsJsonAsync(Bookings, booking)),
            Task.Run(() => secondClient.PostAsJsonAsync(Bookings, booking)));

        using var firstResponse = responses[0];
        using var secondResponse = responses[1];
        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict },
            responses.Select(response => response.StatusCode).ToArray());
        Assert.AreEqual(1, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task Availability_FiltersActiveResourcesAndReturnsOnlyPublicIntervals()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var user = await host.CreateUserAsync("owner@example.test");
        using var client = host.CreateApiClient();
        await LoginAsync(client, user.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var room = await database.Resources.Include(resource => resource.Floor)
            .FirstAsync(resource => resource.Type == ResourceType.Room && resource.Capacity >= 12);
        var amenity = await database.Amenities.FirstAsync();
        if (!await database.ResourceAmenities.AnyAsync(link => link.ResourceId == room.Id && link.AmenityId == amenity.Id))
        {
            database.ResourceAmenities.Add(new ResourceAmenity { ResourceId = room.Id, AmenityId = amenity.Id });
        }
        var inactive = new Resource
        {
            Id = Guid.NewGuid(), Name = "Inactive test room", FloorId = room.FloorId, Type = ResourceType.Room, Capacity = 12
        };
        database.Add(inactive);
        database.ResourceAmenities.Add(new ResourceAmenity { ResourceId = inactive.Id, AmenityId = amenity.Id });
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        var reservation = NewBooking(user.Id, room.Id, start);
        database.Add(reservation);
        await database.SaveChangesAsync();

        var response = await client.GetStringAsync("/api/v1/availability?dateUtc=2030-01-01&startTimeUtc=09:00&endTimeUtc=12:00" +
            $"&officeId={room.Floor.OfficeId}&type=Room&minimumCapacity=12&amenityIds={amenity.Id}");

        var results = System.Text.Json.JsonSerializer.Deserialize<ResourceAvailability[]>(response, System.Text.Json.JsonSerializerOptions.Web);
        Assert.IsNotNull(results);
        var result = results.Single();
        Assert.AreEqual(room.Id, result.Resource.Id);
        CollectionAssert.AreEqual(new[] { true, false, true }, result.Slots.Select(slot => slot.IsAvailable).ToArray());
        Assert.AreEqual(start, result.Slots[1].StartTimeUtc);
        Assert.AreEqual(start.AddHours(1), result.Slots[1].EndTimeUtc);
        Assert.DoesNotContain(reservation.Id.ToString(), response);
        Assert.DoesNotContain(user.Id.ToString(), response);
    }

    [TestMethod]
    public async Task BookingEndpoints_EnforceOwnershipAndRecordHistory()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var owner = await host.CreateUserAsync("owner@example.test");
        var other = await host.CreateUserAsync("other@example.test");
        using var client = host.CreateApiClient();
        using var otherClient = host.CreateApiClient();
        await LoginAsync(client, owner.Email!);
        await LoginAsync(otherClient, other.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var desk = await database.Resources.FirstAsync(resource => resource.Type == ResourceType.Desk);
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        var request = new SaveBookingRequest(desk.Id, start, start.AddHours(1));
        using var created = await client.PostAsJsonAsync(Bookings, request);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var booking = await created.Content.ReadFromJsonAsync<BookingDetails>();
        var url = $"{Bookings}/{booking!.Id}";
        var rescheduled = request with { EndTimeUtc = start.AddMinutes(45) };

        using var hidden = await otherClient.GetAsync(url);
        using var deniedUpdate = await otherClient.PutAsJsonAsync(url, rescheduled);
        using var deniedCancel = await otherClient.PostAsync(url + "/cancel", null);
        using var edited = await client.PutAsJsonAsync(url, rescheduled);
        using var cancelled = await client.PostAsync(url + "/cancel", null);
        using var second = await client.PostAsJsonAsync(Bookings, request);
        Assert.AreEqual(HttpStatusCode.Created, second.StatusCode);
        var secondBooking = await second.Content.ReadFromJsonAsync<BookingDetails>();
        host.Clock.Now = new DateTimeOffset(start.AddHours(2));
        var history = await client.GetFromJsonAsync<BookingPage>(Bookings + "/history?status=Completed&pageSize=1");

        Assert.AreEqual(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, deniedUpdate.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, deniedCancel.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, edited.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.AreEqual(BookingStatus.Cancelled, (await cancelled.Content.ReadFromJsonAsync<BookingDetails>())!.Status);
        Assert.AreEqual(1, history!.TotalCount);
        Assert.AreEqual(secondBooking!.Id, history.Items.Single().Id);
        var audit = await client.GetFromJsonAsync<BookingAuditPage>(url + "/audit");
        Assert.IsTrue(audit!.Items.All(record => record.ChangedByUserId == owner.Id));
        CollectionAssert.AreEquivalent(new[] { "Created", "Updated", "Cancelled" },
            audit.Items.Select(record => record.Action).ToArray());
        Assert.IsTrue(await database.BookingAuditLogs.AnyAsync(record =>
            record.BookingId == secondBooking.Id && record.Action == "Completed"));
    }

    [TestMethod]
    [DataRow(ManagerDecision.Approve, BookingStatus.Approved)]
    [DataRow(ManagerDecision.Reject, BookingStatus.Rejected)]
    public async Task ManagerDecision_EnforcesTeamEligibilityAndRecordsOutcome(
        ManagerDecision decision, BookingStatus expectedStatus)
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var teamId = DatabaseSeed.DevelopmentTeamId;
        var employee = await host.CreateUserAsync("employee@example.test", teamId: teamId);
        var manager = await host.CreateUserAsync("manager@example.test", "Manager", teamId);
        var outsider = await host.CreateUserAsync("outsider@example.test", "Manager");
        using var client = host.CreateApiClient();
        await LoginAsync(client, manager.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var room = await database.Resources.FirstAsync(resource => resource.Type == ResourceType.Room && resource.Capacity >= 12);
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        var pending = NewBooking(employee.Id, room.Id, start, BookingStatus.Pending);
        var own = NewBooking(manager.Id, room.Id, start.AddHours(1), BookingStatus.Pending);
        var outsideTeam = NewBooking(outsider.Id, room.Id, start.AddHours(2), BookingStatus.Pending);
        database.AddRange(pending, own, outsideTeam);
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        const string managerPath = "/api/v1/manager/bookings";
        var list = await client.GetFromJsonAsync<TeamBookingPage>(managerPath + "?status=Pending");
        var reason = decision == ManagerDecision.Reject ? "Needs a smaller room" : null;
        var request = new BookingDecisionRequest(decision, reason);
        using var unauthorized = await client.PostAsJsonAsync($"{managerPath}/{outsideTeam.Id}/decision", request);
        using var self = await client.PostAsJsonAsync($"{managerPath}/{own.Id}/decision", request);
        var decisionUrl = $"{managerPath}/{pending.Id}/decision";
        if (decision == ManagerDecision.Reject)
        {
            using var missingReason = await client.PostAsJsonAsync(decisionUrl, new BookingDecisionRequest(decision, "  "));
            Assert.AreEqual(HttpStatusCode.BadRequest, missingReason.StatusCode);
        }
        using var decided = await client.PostAsJsonAsync(decisionUrl, request);
        using var repeated = await client.PostAsJsonAsync(decisionUrl, request);

        Assert.AreEqual(2, list!.TotalCount);
        Assert.AreEqual(HttpStatusCode.NotFound, unauthorized.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, self.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, decided.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.AreEqual(expectedStatus, (await database.Bookings.FindAsync(pending.Id))!.Status);
        var audit = await database.BookingAuditLogs.SingleAsync(log => log.BookingId == pending.Id);
        var notification = await database.Notifications.SingleAsync(item => item.BookingId == pending.Id);
        Assert.AreEqual(manager.Id, audit.ChangedByUserId);
        Assert.AreEqual(expectedStatus.ToString(), audit.Action);
        Assert.AreEqual(employee.Id, notification.UserId);
        if (reason is not null)
        {
            StringAssert.Contains(audit.NewValues!, reason);
            StringAssert.Contains(notification.Message, reason);
        }
    }

    [TestMethod]
    [DataRow(ResourceType.Desk, BookingStatus.Approved)]
    [DataRow(ResourceType.Room, BookingStatus.Pending)]
    public async Task RecurringBooking_PersistsSuccessfulWeeksAndReportsIndividualConflict(
        ResourceType type, BookingStatus expectedStatus)
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var owner = await host.CreateUserAsync("owner@example.test");
        var other = await host.CreateUserAsync("other@example.test");
        using var client = host.CreateApiClient();
        await LoginAsync(client, owner.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resource = await database.Resources.FirstAsync(item => item.Type == type &&
            (type == ResourceType.Desk || item.Capacity > 10));
        var start = host.Clock.Now.UtcDateTime.AddHours(1);
        database.Add(NewBooking(other.Id, resource.Id, start.AddDays(7)));
        await database.SaveChangesAsync();

        using var response = await client.PostAsJsonAsync(Bookings + "/recurring",
            new RecurringBookingRequest(resource.Id, start, start.AddHours(1), 3));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<RecurringBookingResult>();
        Assert.IsNotNull(result?.RecurrenceId);
        Assert.HasCount(3, result.Occurrences);
        Assert.AreEqual(expectedStatus, result.Occurrences[0].Booking?.Status);
        Assert.AreEqual("Conflict", result.Occurrences[1].Error);
        Assert.IsNull(result.Occurrences[1].Booking);
        Assert.AreEqual(start.AddDays(14), result.Occurrences[2].Booking?.StartTimeUtc);
        var recurrence = await database.BookingRecurrences.SingleAsync();
        Assert.AreEqual(result.RecurrenceId, recurrence.Id);
        Assert.AreEqual(owner.Id, recurrence.UserId);
        Assert.AreEqual(2, recurrence.OccurrenceCount);
        Assert.AreEqual(2, await database.Bookings.CountAsync(booking => booking.RecurrenceId == recurrence.Id));
    }

    private static Booking NewBooking(Guid userId, Guid resourceId, DateTime start, BookingStatus status = BookingStatus.Approved) =>
        new() { Id = Guid.NewGuid(), UserId = userId, ResourceId = resourceId, StartTimeUtc = start,
            EndTimeUtc = start.AddHours(1), Status = status };

    private static async Task AssertOverlapTriggerAsync(ApplicationDbContext database)
    {
        var failure = await Assert.ThrowsExactlyAsync<DbUpdateException>(() => database.SaveChangesAsync());
        Assert.IsInstanceOfType<SqliteException>(failure.InnerException);
        const int triggerConstraint = 1811;
        Assert.AreEqual(triggerConstraint, ((SqliteException)failure.InnerException!).SqliteExtendedErrorCode);
    }
}


