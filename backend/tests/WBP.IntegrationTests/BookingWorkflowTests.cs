using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Application.Bookings;
using WBP.Application.Notifications;
using WBP.Application.Reports;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

[TestClass]
public class BookingWorkflowTests
{
    private const string BookingPath = "/api/v1/bookings";
    private const string ManagerPath = "/api/v1/manager/bookings";
    private const string NotificationsPath = "/api/v1/notifications";
    private const string ReportsPath = "/api/v1/admin/reports";
    private readonly AuthTestHost host = new();
    private readonly DateTime tomorrowUtc = DateTime.UtcNow.Date.AddDays(1);
    private readonly string password = $"Aa1!{Guid.NewGuid():N}"[..12];
    private HttpClient client = null!;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        client.DefaultRequestHeaders.Add("X-WBP-CSRF", "1");
        await host.ApplyMigrationsAsync();
    }

    [TestCleanup]
    public void Cleanup()
    {
        client.Dispose();
        host.Dispose();
    }

    [TestMethod]
    [DataRow(ManagerDecision.Approve, BookingStatus.Approved)]
    [DataRow(ManagerDecision.Reject, BookingStatus.Rejected)]
    public async Task AssignedManagerCanDecidePendingTeamBookingAndNotifyOwner(ManagerDecision decision, BookingStatus expectedStatus)
    {
        var teamId = await GetDevelopmentTeamAsync();
        var admin = await AddAccountAsync(WbpRoles.Admin);
        var manager = await AddAccountAsync(WbpRoles.Manager, teamId);
        var employee = await AddAccountAsync(WbpRoles.Employee, teamId);
        UseAccessToken(admin);
        using var assignment = await client.PutAsJsonAsync($"/api/v1/teams/{teamId}/manager",
            new SetTeamManagerRequest(manager.Id));
        Assert.AreEqual(HttpStatusCode.NoContent, assignment.StatusCode);
        var roomId = await GetResourceIdAsync("Lotus");
        UseAccessToken(employee);
        var booking = await CreateBookingAsync(roomId, tomorrowUtc.AddHours(9));
        UseAccessToken(manager);

        var teamBookings = await client.GetFromJsonAsync<TeamBookingPage>($"{ManagerPath}?status=Pending&pageSize=1");
        var managerInbox = await client.GetFromJsonAsync<PageResult<NotificationDetails>>($"{NotificationsPath}?isRead=false");
        using var response = await client.PostAsJsonAsync($"{ManagerPath}/{booking.Id}/decision",
            new BookingDecisionRequest(decision, "Team review"));
        using var repeat = await client.PostAsJsonAsync($"{ManagerPath}/{booking.Id}/decision",
            new BookingDecisionRequest(decision, null));
        UseAccessToken(employee);
        var inbox = await client.GetFromJsonAsync<PageResult<NotificationDetails>>($"{NotificationsPath}?isRead=false");
        var audit = await client.GetFromJsonAsync<BookingAuditPage>($"{BookingPath}/{booking.Id}/audit");
        var decisionNotice = inbox!.Items.Single(item => item.Message.Contains("Team review", StringComparison.Ordinal));
        using var markRead = await client.PatchAsync($"{NotificationsPath}/{decisionNotice.Id}/read", null);
        var readInbox = await client.GetFromJsonAsync<PageResult<NotificationDetails>>($"{NotificationsPath}?isRead=true");
        UseAccessToken(manager);
        using var readSomeoneElsesNotification = await client.PatchAsync($"{NotificationsPath}/{decisionNotice.Id}/read", null);

        Assert.AreEqual(booking.Id, teamBookings!.Items.Single().Booking.Id);
        Assert.AreEqual(booking.Id, managerInbox!.Items.Single().BookingId);
        Assert.AreEqual(expectedStatus, (await ReadAsync<BookingDetails>(response, HttpStatusCode.OK)).Status);
        Assert.AreEqual(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, markRead.StatusCode);
        Assert.AreEqual(decisionNotice.Id, readInbox!.Items.Single().Id);
        Assert.AreEqual(HttpStatusCode.NotFound, readSomeoneElsesNotification.StatusCode);
        var decisionAudit = audit!.Items.Single(item => item.Action == expectedStatus.ToString());
        Assert.AreEqual(manager.Id, decisionAudit.ChangedByUserId);
        using var oldValues = JsonDocument.Parse(decisionAudit.PreviousValues!);
        using var newValues = JsonDocument.Parse(decisionAudit.NewValues!);
        Assert.AreEqual("Pending", oldValues.RootElement.GetProperty("status").GetString());
        Assert.AreEqual(expectedStatus.ToString(), newValues.RootElement.GetProperty("status").GetString());
        Assert.AreEqual("Team review", newValues.RootElement.GetProperty("reason").GetString());
        UseAccessToken(admin);
        var adminAudit = await client.GetFromJsonAsync<BookingAuditPage>($"/api/v1/admin/bookings/{booking.Id}/audit");
        Assert.AreEqual(2, adminAudit!.TotalCount);
    }

    [TestMethod]
    public async Task ManagerCannotDecideOutsideTheirTeamOrApproveTheirOwnBooking()
    {
        var teamId = await GetDevelopmentTeamAsync();
        var manager = await AddAccountAsync(WbpRoles.Manager, teamId);
        var outsider = await AddAccountAsync(WbpRoles.Employee);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await database.Teams.Where(team => team.Id == teamId)
            .ExecuteUpdateAsync(update => update.SetProperty(team => team.ManagerId, manager.Id));
        UseAccessToken(outsider);
        var booking = await CreateBookingAsync(await GetResourceIdAsync("Lotus"), tomorrowUtc.AddHours(9));

        using var employeeList = await client.GetAsync(ManagerPath);
        UseAccessToken(manager);
        var teamBookings = await client.GetFromJsonAsync<TeamBookingPage>(ManagerPath);
        using var decision = await client.PostAsJsonAsync($"{ManagerPath}/{booking.Id}/decision",
            new BookingDecisionRequest(ManagerDecision.Approve, null));
        using var audit = await client.GetAsync($"{BookingPath}/{booking.Id}/audit");
        var ownBooking = await CreateBookingAsync(booking.ResourceId, tomorrowUtc.AddHours(10));
        using var ownDecision = await client.PostAsJsonAsync($"{ManagerPath}/{ownBooking.Id}/decision",
            new BookingDecisionRequest(ManagerDecision.Approve, null));

        Assert.AreEqual(HttpStatusCode.Forbidden, employeeList.StatusCode);
        Assert.AreEqual(0, teamBookings!.TotalCount);
        Assert.AreEqual(HttpStatusCode.NotFound, decision.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, audit.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, ownDecision.StatusCode);
    }

    [TestMethod]
    public async Task RecurrenceReportsConflictingWeekAndSavesTheOtherOccurrences()
    {
        var blocker = await AddAccountAsync(WbpRoles.Employee);
        var employee = await AddAccountAsync(WbpRoles.Employee);
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        var start = tomorrowUtc.AddHours(9);
        UseAccessToken(blocker);
        await CreateBookingAsync(resourceId, start.AddDays(7));
        UseAccessToken(employee);

        using var response = await client.PostAsJsonAsync($"{BookingPath}/recurring",
            new RecurringBookingRequest(resourceId, start, start.AddHours(1), 4));

        var series = await ReadAsync<RecurringBookingResult>(response, HttpStatusCode.OK);
        Assert.IsNotNull(series.RecurrenceId);
        Assert.HasCount(4, series.Occurrences);
        Assert.AreEqual(start.AddDays(7), series.Occurrences[1].StartTimeUtc);
        Assert.IsNull(series.Occurrences[1].Booking);
        Assert.AreEqual("Conflict", series.Occurrences[1].Error);
        Assert.AreEqual(BookingService.OverlapMessage, series.Occurrences[1].Message);
        Assert.AreEqual(3, series.Occurrences.Count(item => item.Booking?.RecurrenceId == series.RecurrenceId));
        Assert.AreEqual(start.AddDays(21), series.Occurrences[3].StartTimeUtc);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var recurrence = await database.BookingRecurrences.Include(item => item.Bookings).SingleAsync();
        Assert.AreEqual(employee.Id, recurrence.UserId);
        Assert.AreEqual(3, recurrence.OccurrenceCount);
        Assert.HasCount(3, recurrence.Bookings);
        Assert.AreEqual(3, await database.BookingAuditLogs.CountAsync(entry => entry.ChangedByUserId == employee.Id));
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(3)]
    public async Task RecurrenceEnforcesBothTheHardAndConfiguredLimits(int requestedOccurrences)
    {
        var employee = await AddAccountAsync(WbpRoles.Employee);
        UseAccessToken(employee);
        var resourceId = await GetResourceIdAsync("Hot Desk 1");
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await database.Policies.ExecuteUpdateAsync(update => update.SetProperty(policy => policy.MaximumWeeklyRecurrenceOccurrences, 2));

        using var response = await client.PostAsJsonAsync($"{BookingPath}/recurring",
            new RecurringBookingRequest(resourceId, tomorrowUtc, tomorrowUtc.AddHours(1), requestedOccurrences));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(0, await database.BookingRecurrences.CountAsync());
    }

    [TestMethod]
    public async Task ReportsClipUtilizationAndRankResourcesUsingConfirmedBookings()
    {
        var admin = await AddAccountAsync(WbpRoles.Admin);
        var employee = await AddAccountAsync(WbpRoles.Employee);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeRoom = await database.Resources.Include(resource => resource.Floor).SingleAsync(resource => resource.Name == "Lotus");
        var inactiveRoom = await database.Resources.SingleAsync(resource => resource.Name == "Orchid");
        inactiveRoom.IsActive = false;
        database.Bookings.AddRange(
            NewBooking(employee.Id, activeRoom.Id, tomorrowUtc.AddMinutes(-30), tomorrowUtc.AddHours(1), BookingStatus.Approved),
            NewBooking(employee.Id, activeRoom.Id, tomorrowUtc.AddHours(2), tomorrowUtc.AddHours(3), BookingStatus.Completed),
            NewBooking(employee.Id, activeRoom.Id, tomorrowUtc.AddHours(3), tomorrowUtc.AddHours(4), BookingStatus.Pending),
            NewBooking(employee.Id, inactiveRoom.Id, tomorrowUtc.AddHours(2), tomorrowUtc.AddHours(3), BookingStatus.Approved));
        await database.SaveChangesAsync();
        var startDate = tomorrowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var endDate = tomorrowUtc.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var filters = $"startDateUtc={startDate}&endDateUtc={endDate}&officeId={activeRoom.Floor.OfficeId}&type=Room";

        UseAccessToken(employee);
        using var forbidden = await client.GetAsync($"{ReportsPath}/utilization?{filters}");
        UseAccessToken(admin);
        var utilization = await client.GetFromJsonAsync<PageResult<UtilizationRow>>($"{ReportsPath}/utilization?{filters}");
        var ranking = await client.GetFromJsonAsync<PageResult<MostBookedResource>>(
            $"{ReportsPath}/most-booked-resources?{filters}&pageSize=1");
        var secondPage = await client.GetFromJsonAsync<PageResult<MostBookedResource>>(
            $"{ReportsPath}/most-booked-resources?{filters}&pageSize=1&page=2");

        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var group = utilization!.Items.Single();
        Assert.AreEqual(1, group.ResourceCount);
        Assert.AreEqual(1440, group.AvailableMinutes);
        Assert.AreEqual(120, group.BookedMinutes);
        Assert.AreEqual(8.33, group.UtilizationPercentage);
        Assert.AreEqual(2, ranking!.TotalCount);
        Assert.AreEqual(activeRoom.Id, ranking.Items.Single().ResourceId);
        Assert.AreEqual(2, ranking.Items.Single().BookingCount);
        Assert.AreEqual(inactiveRoom.Id, secondPage!.Items.Single().ResourceId);
    }

    private async Task<(Guid Id, string AccessToken)> AddAccountAsync(string role, Guid? teamId = null)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role))
        {
            Assert.IsTrue((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        }
        var email = $"{Guid.NewGuid():N}@wbp.example";
        var user = new ApplicationUser { FullName = $"Test {role}", Email = email, UserName = email, TeamId = teamId };
        Assert.IsTrue((await users.CreateAsync(user, password)).Succeeded);
        Assert.IsTrue((await users.AddToRoleAsync(user, role)).Succeeded);
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        var tokens = await ReadAsync<AccessTokenResponse>(login, HttpStatusCode.OK);
        return (user.Id, tokens.AccessToken);
    }

    private void UseAccessToken((Guid Id, string AccessToken) account) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);

    private async Task<Guid> GetDevelopmentTeamAsync()
    {
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await database.Teams.Select(team => team.Id).SingleAsync();
    }

    private async Task<Guid> GetResourceIdAsync(string resourceName)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await database.Resources.Where(resource => resource.Name == resourceName).Select(resource => resource.Id).SingleAsync();
    }

    private async Task<BookingDetails> CreateBookingAsync(Guid resourceId, DateTime start)
    {
        using var response = await client.PostAsJsonAsync(BookingPath, new SaveBookingRequest(resourceId, start, start.AddHours(1)));
        return await ReadAsync<BookingDetails>(response, HttpStatusCode.Created);
    }

    private static Booking NewBooking(Guid userId, Guid resourceId, DateTime start, DateTime end, BookingStatus status) =>
        new() { Id = Guid.NewGuid(), UserId = userId, ResourceId = resourceId, StartTimeUtc = start, EndTimeUtc = end, Status = status };

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode, await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<T>();
        Assert.IsNotNull(result);
        return result;
    }
}
