using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.API.Authentication;
using WBP.Application.Bookings;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

[TestClass]
public class BookingApiTests
{
    private const string BookingPath = "/api/v1/bookings";
    private const string AvailabilityPath = "/api/v1/availability";
    private readonly DateTime tomorrowUtc = DateTime.UtcNow.Date.AddDays(1);
    private readonly AuthTestHost host = new();
    private HttpClient client = null!;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        await host.ApplyMigrationsAsync();
    }

    [TestCleanup]
    public void Cleanup()
    {
        client.Dispose();
        host.Dispose();
    }

    [TestMethod]
    public async Task AvailabilityFiltersActiveResourcesAndReturnsOnlyFreeAndBusyTimes()
    {
        var owner = await CreateAccountAsync();
        var visitor = await CreateAccountAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var room = await database.Resources.Include(resource => resource.Floor).SingleAsync(resource => resource.Name == "Lotus");
        var projector = await database.Amenities.SingleAsync(amenity => amenity.Name == "Projector");
        var whiteboard = await database.Amenities.SingleAsync(amenity => amenity.Name == "Whiteboard");
        database.ResourceAmenities.Add(new ResourceAmenity { ResourceId = room.Id, AmenityId = whiteboard.Id });
        var inactiveRoom = new Resource
        {
            Name = "Inactive Large Room", FloorId = room.FloorId, Type = ResourceType.Room, Capacity = room.Capacity,
            IsActive = false
        };
        inactiveRoom.ResourceAmenities.Add(new ResourceAmenity { AmenityId = projector.Id });
        inactiveRoom.ResourceAmenities.Add(new ResourceAmenity { AmenityId = whiteboard.Id });
        database.Resources.Add(inactiveRoom);
        var reservations = new[]
        {
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(8), tomorrowUtc.AddHours(10), BookingStatus.Pending),
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(10), tomorrowUtc.AddHours(11), BookingStatus.Approved),
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(12), tomorrowUtc.AddHours(13), BookingStatus.Approved),
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(11), tomorrowUtc.AddHours(12), BookingStatus.Cancelled),
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(11), tomorrowUtc.AddHours(12), BookingStatus.Rejected),
            SeedBooking(owner.UserId, room.Id, tomorrowUtc.AddHours(13), tomorrowUtc.AddHours(14), BookingStatus.Completed)
        };
        database.Bookings.AddRange(reservations);
        await database.SaveChangesAsync();
        UseAccessToken(visitor.AccessToken);
        var date = tomorrowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var response = await client.GetAsync($"{AvailabilityPath}?officeId={room.Floor.OfficeId}&dateUtc={date}" +
            $"&startTimeUtc=09:00&endTimeUtc=14:00&type=Room&minimumCapacity=10&amenityIds={projector.Id}&amenityIds={whiteboard.Id}");
        var results = await ReadAsync<ResourceAvailability[]>(response, HttpStatusCode.OK);
        var json = await response.Content.ReadAsStringAsync();

        var result = results.Single();
        Assert.AreEqual(room.Id, result.Resource.Id);
        CollectionAssert.AreEqual(new[]
        {
            new AvailabilitySlot(tomorrowUtc.AddHours(9), tomorrowUtc.AddHours(11), false),
            new AvailabilitySlot(tomorrowUtc.AddHours(11), tomorrowUtc.AddHours(12), true),
            new AvailabilitySlot(tomorrowUtc.AddHours(12), tomorrowUtc.AddHours(13), false),
            new AvailabilitySlot(tomorrowUtc.AddHours(13), tomorrowUtc.AddHours(14), true)
        }, result.Slots.ToArray());
        Assert.IsFalse(json.Contains(owner.UserId.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(reservations.Any(booking => json.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task ResourceWithoutReservationsIsFreeForTheEntireRequestedPeriod()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var date = tomorrowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var results = await client.GetFromJsonAsync<ResourceAvailability[]>(
            $"{AvailabilityPath}?dateUtc={date}&startTimeUtc=08:00&endTimeUtc=09:00&type=Desk&minimumCapacity=1");

        var resource = results!.Single(item => item.Resource.Id == resourceId);
        Assert.AreEqual(new AvailabilitySlot(tomorrowUtc.AddHours(8), tomorrowUtc.AddHours(9), true), resource.Slots.Single());
    }

    [TestMethod]
    public async Task CreationUsesTheAuthenticatedOwnerAndWritesAnAuditEntry()
    {
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        var request = new { ResourceId = resourceId, StartTimeUtc = start, EndTimeUtc = start.AddHours(1), UserId = Guid.NewGuid() };

        using var response = await client.PostAsJsonAsync(BookingPath, request);
        var booking = await ReadAsync<BookingDetails>(response, HttpStatusCode.Created);

        Assert.AreEqual(BookingStatus.Approved, booking.Status);
        Assert.AreEqual(start, booking.StartTimeUtc);
        Assert.AreEqual(DateTimeKind.Utc, booking.StartTimeUtc.Kind);
        Assert.IsTrue(response.Headers.Location!.AbsolutePath.EndsWith(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await database.Bookings.Include(item => item.AuditLogs).SingleAsync();
        Assert.AreEqual(owner.UserId, stored.UserId);
        var audit = stored.AuditLogs.Single();
        Assert.AreEqual("Created", audit.Action);
        Assert.AreEqual(owner.UserId, audit.ChangedByUserId);
        Assert.AreEqual(DateTimeKind.Utc, audit.ChangedAtUtc.Kind);
        Assert.IsNull(audit.PreviousValues);
        Assert.AreEqual("Approved", ReadAuditStatus(audit.NewValues));
    }

    [TestMethod]
    public async Task PendingRoomBlocksOverlapButAllowsConsecutiveBookings()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Lotus");
        var original = await BookAsync(resourceId, tomorrowUtc.AddHours(9), durationMinutes: 60);

        using var overlap = await client.PostAsJsonAsync(BookingPath,
            new SaveBookingRequest(resourceId, tomorrowUtc.AddHours(9).AddMinutes(30), tomorrowUtc.AddHours(11)));
        var next = await BookAsync(resourceId, tomorrowUtc.AddHours(10), durationMinutes: 60);

        Assert.AreEqual(BookingStatus.Pending, original.Status);
        await AssertProblemAsync(overlap, HttpStatusCode.Conflict);
        Assert.AreEqual(original.EndTimeUtc, next.StartTimeUtc);
        Assert.HasCount(2, (await client.GetFromJsonAsync<BookingPage>(BookingPath))!.Items);
    }

    [TestMethod]
    public async Task ConcurrentRequestsForTheSameResourceHaveOneWinnerAndOneAuditEntry()
    {
        var firstOwner = await CreateAccountAsync();
        var secondOwner = await CreateAccountAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        var request = new SaveBookingRequest(resourceId, start, start.AddHours(1));
        using var firstRequest = CreateBookingMessage(request, firstOwner.AccessToken);
        using var secondRequest = CreateBookingMessage(request, secondOwner.AccessToken);

        var firstWrite = client.SendAsync(firstRequest);
        var secondWrite = client.SendAsync(secondRequest);
        using var firstResponse = await firstWrite;
        using var secondResponse = await secondWrite;

        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict },
            new[] { firstResponse.StatusCode, secondResponse.StatusCode });
        await AssertProblemAsync(firstResponse.IsSuccessStatusCode ? secondResponse : firstResponse, HttpStatusCode.Conflict);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.AreEqual(1, await database.Bookings.CountAsync());
        Assert.AreEqual(1, await database.BookingAuditLogs.CountAsync());
    }

    [TestMethod]
    [DataRow("Lotus", 241)]
    [DataRow("Hot Desk 1", 481)]
    public async Task BookingCannotExceedResourceDurationLimit(string resourceName, int durationMinutes)
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync(resourceName);
        var start = tomorrowUtc.AddHours(9);

        using var response = await client.PostAsJsonAsync(BookingPath,
            new SaveBookingRequest(resourceId, start, start.AddMinutes(durationMinutes)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task BookingRequiresEndTimeAfterStartTime(int durationMinutes)
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);

        using var response = await client.PostAsJsonAsync(BookingPath,
            new SaveBookingRequest(resourceId, start, start.AddMinutes(durationMinutes)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task AvailabilityRejectsAReversedTimeWindow()
    {
        await SignInAsync();
        var date = tomorrowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var response = await client.GetAsync(
            $"{AvailabilityPath}?dateUtc={date}&startTimeUtc=10:00&endTimeUtc=09:00");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task BookingCannotStartBeyondTheAdvanceLimit()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddDays(31);

        using var response = await client.PostAsJsonAsync(BookingPath, new SaveBookingRequest(resourceId, start, start.AddHours(1)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task InactiveResourceCannotBeBooked()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await database.Resources.Where(resource => resource.Id == resourceId)
            .ExecuteUpdateAsync(update => update.SetProperty(resource => resource.IsActive, false));
        var start = tomorrowUtc.AddHours(9);

        using var response = await client.PostAsJsonAsync(BookingPath, new SaveBookingRequest(resourceId, start, start.AddHours(1)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task ActiveLimitCountsPendingBookingsButExcludesTheBookingBeingUpdated()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Lotus");
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await database.Policies.ExecuteUpdateAsync(update => update.SetProperty(policy => policy.MaximumActiveBookings, 1));
        var start = tomorrowUtc.AddHours(9);
        var original = await BookAsync(resourceId, start, durationMinutes: 60);

        using var rejected = await client.PostAsJsonAsync(BookingPath,
            new SaveBookingRequest(resourceId, start.AddHours(2), start.AddHours(3)));
        using var updated = await client.PutAsJsonAsync($"{BookingPath}/{original.Id}",
            new SaveBookingRequest(resourceId, start.AddMinutes(15), start.AddHours(1)));

        await AssertProblemAsync(rejected, HttpStatusCode.Conflict);
        Assert.AreEqual(start.AddMinutes(15), (await ReadAsync<BookingDetails>(updated, HttpStatusCode.OK)).StartTimeUtc);
    }

    [TestMethod]
    public async Task MovingToALargeRoomReevaluatesApprovalAndAuditsTheChange()
    {
        var owner = await SignInAsync();
        var deskId = await GetResourceIdAsync("Hot Desk 1");
        var roomId = await GetResourceIdAsync("Lotus");
        var start = tomorrowUtc.AddHours(9);
        var original = await BookAsync(deskId, start, durationMinutes: 60);

        using var response = await client.PutAsJsonAsync($"{BookingPath}/{original.Id}",
            new SaveBookingRequest(roomId, start, start.AddHours(1)));
        var updated = await ReadAsync<BookingDetails>(response, HttpStatusCode.OK);

        Assert.AreEqual(BookingStatus.Pending, updated.Status);
        Assert.AreEqual(roomId, updated.ResourceId);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await database.BookingAuditLogs.SingleAsync(entry => entry.BookingId == original.Id && entry.Action == "Updated");
        Assert.AreEqual(owner.UserId, audit.ChangedByUserId);
        Assert.AreEqual("Approved", ReadAuditStatus(audit.PreviousValues));
        Assert.AreEqual("Pending", ReadAuditStatus(audit.NewValues));
    }

    [TestMethod]
    public async Task UpdatingIntoAnotherReservationIsRejected()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        var first = await BookAsync(resourceId, start, durationMinutes: 60);
        await BookAsync(resourceId, start.AddHours(1), durationMinutes: 60);

        using var response = await client.PutAsJsonAsync($"{BookingPath}/{first.Id}",
            new SaveBookingRequest(resourceId, start, start.AddMinutes(61)));

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
        var stored = await client.GetFromJsonAsync<BookingDetails>($"{BookingPath}/{first.Id}");
        Assert.AreEqual(first.EndTimeUtc, stored!.EndTimeUtc);
    }

    [TestMethod]
    public async Task CancellationKeepsTheBookingFreesTheSlotAndWritesAnAuditEntry()
    {
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        var original = await BookAsync(resourceId, start, durationMinutes: 60);

        using var response = await client.PostAsync($"{BookingPath}/{original.Id}/cancel", null);
        var cancelled = await ReadAsync<BookingDetails>(response, HttpStatusCode.OK);
        var replacement = await BookAsync(resourceId, start, durationMinutes: 60);

        Assert.AreEqual(BookingStatus.Cancelled, cancelled.Status);
        Assert.AreNotEqual(original.Id, replacement.Id);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await database.BookingAuditLogs.SingleAsync(entry => entry.BookingId == original.Id && entry.Action == "Cancelled");
        Assert.AreEqual(owner.UserId, audit.ChangedByUserId);
        Assert.AreEqual("Approved", ReadAuditStatus(audit.PreviousValues));
        Assert.AreEqual("Cancelled", ReadAuditStatus(audit.NewValues));
        Assert.AreEqual(2, await database.Bookings.CountAsync());
    }

    [TestMethod]
    public async Task PastReservationsCannotBeCreatedChangedOrCancelled()
    {
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var past = tomorrowUtc.AddDays(-2);
        var existing = await InsertBookingAsync(owner.UserId, resourceId, past, BookingStatus.Approved);

        using var create = await client.PostAsJsonAsync(BookingPath, new SaveBookingRequest(resourceId, past, past.AddHours(1)));
        using var update = await client.PutAsJsonAsync($"{BookingPath}/{existing.Id}",
            new SaveBookingRequest(resourceId, tomorrowUtc, tomorrowUtc.AddHours(1)));
        using var cancel = await client.PostAsync($"{BookingPath}/{existing.Id}/cancel", null);

        await AssertProblemAsync(create, HttpStatusCode.BadRequest);
        await AssertProblemAsync(update, HttpStatusCode.Conflict);
        await AssertProblemAsync(cancel, HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task AnonymousRequestsCannotReadAvailabilityOrBookings()
    {
        var date = tomorrowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var availability = await client.GetAsync($"{AvailabilityPath}?dateUtc={date}&startTimeUtc=09:00&endTimeUtc=10:00");
        using var bookings = await client.GetAsync(BookingPath);

        await AssertProblemAsync(availability, HttpStatusCode.Unauthorized);
        await AssertProblemAsync(bookings, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task AnotherUserCannotViewUpdateOrCancelTheBooking()
    {
        await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        var booking = await BookAsync(resourceId, start, durationMinutes: 60);
        await SignInAsync();

        using var get = await client.GetAsync($"{BookingPath}/{booking.Id}");
        using var update = await client.PutAsJsonAsync($"{BookingPath}/{booking.Id}",
            new SaveBookingRequest(resourceId, start.AddHours(1), start.AddHours(2)));
        using var cancel = await client.PostAsync($"{BookingPath}/{booking.Id}/cancel", null);
        var list = await client.GetFromJsonAsync<BookingPage>(BookingPath);

        await AssertProblemAsync(get, HttpStatusCode.NotFound);
        await AssertProblemAsync(update, HttpStatusCode.NotFound);
        await AssertProblemAsync(cancel, HttpStatusCode.NotFound);
        Assert.AreEqual(0, list!.TotalCount);
    }

    [TestMethod]
    public async Task HistoryCompletesElapsedApprovedBookingsOnceAndPaginatesByStatus()
    {
        var otherOwner = await CreateAccountAsync();
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var past = tomorrowUtc.AddDays(-2);
        var older = await InsertBookingAsync(owner.UserId, resourceId, past.AddHours(8), BookingStatus.Approved);
        var newer = await InsertBookingAsync(owner.UserId, resourceId, past.AddHours(9), BookingStatus.Approved);
        await InsertBookingAsync(owner.UserId, resourceId, past.AddHours(10), BookingStatus.Cancelled);
        await InsertBookingAsync(owner.UserId, resourceId, past.AddHours(11), BookingStatus.Pending);
        await InsertBookingAsync(otherOwner.UserId, resourceId, past.AddHours(12), BookingStatus.Approved);

        var firstPage = await client.GetFromJsonAsync<BookingPage>($"{BookingPath}/history?status=Completed&pageSize=1");
        var secondPage = await client.GetFromJsonAsync<BookingPage>($"{BookingPath}/history?status=Completed&page=2&pageSize=1");
        var pendingHistory = await client.GetFromJsonAsync<BookingPage>($"{BookingPath}/history?status=Pending");

        Assert.AreEqual(2, firstPage!.TotalCount);
        Assert.AreEqual(newer.Id, firstPage.Items.Single().Id);
        Assert.AreEqual(older.Id, secondPage!.Items.Single().Id);
        Assert.AreEqual(BookingStatus.Pending, pendingHistory!.Items.Single().Status);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var completions = await database.BookingAuditLogs.OrderBy(entry => entry.BookingId).ToListAsync();
        Assert.HasCount(2, completions);
        Assert.IsTrue(completions.All(entry => entry.Action == "Completed" && entry.ChangedByUserId == owner.UserId &&
            ReadAuditStatus(entry.PreviousValues) == "Approved" && ReadAuditStatus(entry.NewValues) == "Completed"));
        Assert.AreEqual(1, await database.Bookings.CountAsync(booking => booking.UserId == otherOwner.UserId &&
            booking.Status == BookingStatus.Approved));
    }

    [TestMethod]
    public async Task DetailCompletesAnElapsedBookingOnlyOnce()
    {
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var booking = await InsertBookingAsync(owner.UserId, resourceId, tomorrowUtc.AddDays(-2), BookingStatus.Approved);

        var firstRead = await client.GetFromJsonAsync<BookingDetails>($"{BookingPath}/{booking.Id}");
        var secondRead = await client.GetFromJsonAsync<BookingDetails>($"{BookingPath}/{booking.Id}");

        Assert.AreEqual(BookingStatus.Completed, firstRead!.Status);
        Assert.AreEqual(BookingStatus.Completed, secondRead!.Status);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.AreEqual(1, await database.BookingAuditLogs.CountAsync(entry => entry.BookingId == booking.Id && entry.Action == "Completed"));
    }

    [TestMethod]
    public async Task TriggerRejectsConflictingWriteAndRollsBackItsAudit()
    {
        var owner = await SignInAsync();
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        await BookAsync(resourceId, start, durationMinutes: 60);
        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IBookingStore>();
        var conflicting = SeedBooking(owner.UserId, resourceId, start, start.AddHours(1), BookingStatus.Approved);

        var exception = await Assert.ThrowsExactlyAsync<BookingException>(() => store.WriteAsync(() =>
        {
            store.AddBooking(conflicting);
            store.AddAuditLog(new BookingAuditLog
            {
                BookingId = conflicting.Id, ChangedByUserId = owner.UserId, Action = "Created", ChangedAtUtc = DateTime.UtcNow
            });
            return Task.FromResult(conflicting.Id);
        }, CancellationToken.None));

        Assert.AreEqual(BookingError.Conflict, exception.Error);
        Assert.AreEqual(BookingService.OverlapMessage, exception.Message);
        await using var verifyScope = host.Services.CreateAsyncScope();
        var database = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.AreEqual(1, await database.Bookings.CountAsync());
        Assert.AreEqual(1, await database.BookingAuditLogs.CountAsync());
    }

    private async Task<(Guid UserId, string AccessToken)> SignInAsync()
    {
        var account = await CreateAccountAsync();
        UseAccessToken(account.AccessToken);
        return account;
    }

    private async Task<(Guid UserId, string AccessToken)> CreateAccountAsync()
    {
        var email = $"{Guid.NewGuid():N}@wbp.example";
        var password = $"Aa1!{Guid.NewGuid():N}"[..12];
        using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Booking Test User", email, password));
        Assert.AreEqual(HttpStatusCode.Created, registration.StatusCode);
        using var loginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, password))
        };
        loginRequest.Headers.Add("X-WBP-CSRF", "1");
        using var login = await client.SendAsync(loginRequest);
        var session = await ReadAsync<AccessTokenResponse>(login, HttpStatusCode.OK);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = await database.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
        return (userId, session.AccessToken);
    }

    private void UseAccessToken(string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static HttpRequestMessage CreateBookingMessage(SaveBookingRequest body, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, BookingPath) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private async Task<Guid> GetResourceIdAsync(string name)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await database.Resources.Where(resource => resource.Name == name).Select(resource => resource.Id).SingleAsync();
    }

    private async Task<BookingDetails> BookAsync(Guid resourceId, DateTime start, int durationMinutes)
    {
        using var response = await client.PostAsJsonAsync(BookingPath,
            new SaveBookingRequest(resourceId, start, start.AddMinutes(durationMinutes)));
        return await ReadAsync<BookingDetails>(response, HttpStatusCode.Created);
    }

    private async Task<Booking> InsertBookingAsync(Guid userId, Guid resourceId, DateTime start, BookingStatus status)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var booking = SeedBooking(userId, resourceId, start, start.AddHours(1), status);
        database.Bookings.Add(booking);
        await database.SaveChangesAsync();
        return booking;
    }

    private static Booking SeedBooking(Guid userId, Guid resourceId, DateTime start, DateTime end, BookingStatus status) =>
        new() { Id = Guid.NewGuid(), UserId = userId, ResourceId = resourceId, StartTimeUtc = start, EndTimeUtc = end, Status = status };

    private static string? ReadAuditStatus(string? values)
    {
        using var document = JsonDocument.Parse(values!);
        return document.RootElement.GetProperty("status").GetString();
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode, await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<T>();
        Assert.IsNotNull(result);
        return result;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        var problem = await ReadAsync<ProblemDetails>(response, expectedStatus);
        Assert.AreEqual((int)expectedStatus, problem.Status);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
