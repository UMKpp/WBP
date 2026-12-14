using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

[TestClass]
public class AdministrationTests
{
    private const string Api = "/api/v1";
    private readonly AuthTestHost host = new();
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
    public async Task CatalogRequiresAuthentication()
    {
        using var response = await client.GetAsync($"{Api}/resources");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    [DataRow(WbpRoles.Employee)]
    [DataRow(WbpRoles.Manager)]
    public async Task NonAdminsCanReadCatalogButCannotCreateOfficesOrListUsers(string role)
    {
        await SignInAsAsync(role);

        using var catalog = await client.GetAsync($"{Api}/resources");
        using var createOffice = await client.PostAsJsonAsync($"{Api}/offices", new SaveOfficeRequest("New Office", "Colombo"));
        using var users = await client.GetAsync($"{Api}/users");
        using var createUser = await client.PostAsJsonAsync($"{Api}/users", new RegisterRequest("New Employee", "new-employee@wbp.example", password));
        using var createTeam = await client.PostAsJsonAsync($"{Api}/teams", new CreateTeamRequest("Design"));

        Assert.AreEqual(HttpStatusCode.OK, catalog.StatusCode);
        await AssertProblemAsync(createOffice, HttpStatusCode.Forbidden);
        await AssertProblemAsync(users, HttpStatusCode.Forbidden);
        await AssertProblemAsync(createUser, HttpStatusCode.Forbidden);
        await AssertProblemAsync(createTeam, HttpStatusCode.Forbidden);
    }

    [TestMethod]
    public async Task AdminCanCreateAnEmployeeAndATeam()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var account = new RegisterRequest("New Employee", "new-employee@wbp.example", password);

        using var user = await client.PostAsJsonAsync($"{Api}/users", account);
        using var duplicateUser = await client.PostAsJsonAsync($"{Api}/users", account);
        using var team = await client.PostAsJsonAsync($"{Api}/teams", new CreateTeamRequest(" Design "));
        using var duplicateTeam = await client.PostAsJsonAsync($"{Api}/teams", new CreateTeamRequest("design"));

        Assert.AreEqual(HttpStatusCode.Created, user.StatusCode);
        await AssertProblemAsync(duplicateUser, HttpStatusCode.Conflict);
        Assert.AreEqual("Design", (await ReadAsync<TeamDetails>(team, HttpStatusCode.Created)).Name);
        await AssertProblemAsync(duplicateTeam, HttpStatusCode.Conflict);
        var matchingUsers = await client.GetFromJsonAsync<PageResult<UserDetails>>($"{Api}/users?search=new-employee");
        CollectionAssert.AreEqual(new[] { WbpRoles.Employee }, matchingUsers!.Items.Single().Roles.ToArray());
    }

    [TestMethod]
    public async Task AdminCanCreateViewUpdateAndDeleteAnEmptyOffice()
    {
        await SignInAsAsync(WbpRoles.Admin);
        using var created = await client.PostAsJsonAsync($"{Api}/offices", new SaveOfficeRequest(" Galle Office ", "Galle"));
        var office = await ReadAsync<OfficeDetails>(created, HttpStatusCode.Created);
        var path = $"{Api}/offices/{office.Id}";

        var savedOffice = await client.GetFromJsonAsync<OfficeDetails>(path);
        using var updated = await client.PutAsJsonAsync(path, new SaveOfficeRequest("Galle Centre", "Fort"));
        using var deleted = await client.DeleteAsync(path);

        Assert.AreEqual("Galle Office", savedOffice?.Name);
        Assert.AreEqual("Galle Centre", (await ReadAsync<OfficeDetails>(updated, HttpStatusCode.OK)).Name);
        Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
        using var missingOffice = await client.GetAsync(path);
        await AssertProblemAsync(missingOffice, HttpStatusCode.NotFound);
    }

    [TestMethod]
    public async Task OfficeListSupportsFilteringAndPagination()
    {
        await SignInAsAsync(WbpRoles.Admin);

        var firstPage = await client.GetFromJsonAsync<PageResult<OfficeDetails>>($"{Api}/offices?pageSize=1");
        var secondPage = await client.GetFromJsonAsync<PageResult<OfficeDetails>>($"{Api}/offices?page=2&pageSize=1");
        var filtered = await client.GetFromJsonAsync<PageResult<OfficeDetails>>($"{Api}/offices?search=colombo");

        Assert.AreEqual(2, firstPage?.TotalCount);
        Assert.AreEqual("Colombo", firstPage?.Items.Single().Name);
        Assert.AreEqual("Kandy", secondPage?.Items.Single().Name);
        Assert.AreEqual("Colombo", filtered?.Items.Single().Name);
    }

    [TestMethod]
    public async Task DuplicateOfficeNameIsRejected()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var duplicateOffice = new SaveOfficeRequest(" colombo ", "New location");

        using var response = await client.PostAsJsonAsync($"{Api}/offices", duplicateOffice);

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task AdminCanManageFloorsWithinAnOffice()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var office = await GetColomboOfficeAsync();
        using var created = await client.PostAsJsonAsync($"{Api}/floors", new SaveFloorRequest(office.Id, 4));
        var floor = await ReadAsync<FloorDetails>(created, HttpStatusCode.Created);
        var path = $"{Api}/floors/{floor.Id}";

        var fetched = await client.GetFromJsonAsync<FloorDetails>(path);
        using var updated = await client.PutAsJsonAsync(path, new SaveFloorRequest(office.Id, 5));
        var floors = await client.GetFromJsonAsync<PageResult<FloorDetails>>($"{Api}/floors?officeId={office.Id}");
        using var deleted = await client.DeleteAsync(path);

        Assert.AreEqual(office.Id, fetched?.OfficeId);
        Assert.AreEqual(5, (await ReadAsync<FloorDetails>(updated, HttpStatusCode.OK)).FloorNumber);
        Assert.IsTrue(floors!.Items.Any(item => item.Id == floor.Id && item.FloorNumber == 5));
        Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [TestMethod]
    public async Task FloorWriteRejectsMissingOfficeAndDuplicateNumber()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var office = await GetColomboOfficeAsync();

        using var missingOffice = await client.PostAsJsonAsync($"{Api}/floors", new SaveFloorRequest(Guid.NewGuid(), 1));
        using var duplicate = await client.PostAsJsonAsync($"{Api}/floors", new SaveFloorRequest(office.Id, 1));

        await AssertProblemAsync(missingOffice, HttpStatusCode.BadRequest);
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task OfficeAndFloorWithDependentsCannotBeDeleted()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var office = await GetColomboOfficeAsync();
        var floor = await GetFirstFloorAsync(office.Id);

        using var officeDelete = await client.DeleteAsync($"{Api}/offices/{office.Id}");
        using var floorDelete = await client.DeleteAsync($"{Api}/floors/{floor.Id}");

        await AssertProblemAsync(officeDelete, HttpStatusCode.Conflict);
        await AssertProblemAsync(floorDelete, HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task AdminCanCreateEditAndViewAmenities()
    {
        await SignInAsAsync(WbpRoles.Admin);
        using var created = await client.PostAsJsonAsync($"{Api}/amenities", new SaveAmenityRequest("Video Camera"));
        var amenity = await ReadAsync<AmenityDetails>(created, HttpStatusCode.Created);
        var path = $"{Api}/amenities/{amenity.Id}";

        using var updated = await client.PutAsJsonAsync(path, new SaveAmenityRequest("Conference Camera"));
        var fetched = await client.GetFromJsonAsync<AmenityDetails>(path);
        var results = await client.GetFromJsonAsync<PageResult<AmenityDetails>>($"{Api}/amenities?search=camera");

        Assert.AreEqual("Conference Camera", (await ReadAsync<AmenityDetails>(updated, HttpStatusCode.OK)).Name);
        Assert.AreEqual(amenity.Id, fetched?.Id);
        Assert.AreEqual(amenity.Id, results?.Items.Single().Id);
    }

    [TestMethod]
    public async Task AdminCanCreateResourceAndReplaceItsAmenities()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var office = await GetColomboOfficeAsync();
        var floor = await GetFirstFloorAsync(office.Id);
        var amenities = await client.GetFromJsonAsync<PageResult<AmenityDetails>>($"{Api}/amenities");
        var projector = amenities!.Items.Single(item => item.Name == "Projector");
        var whiteboard = amenities.Items.Single(item => item.Name == "Whiteboard");
        var monitor = amenities.Items.Single(item => item.Name == "Monitor");
        using var created = await client.PostAsJsonAsync($"{Api}/resources",
            new SaveResourceRequest("Training Room", ResourceType.Room, 14, floor.Id, true, [projector.Id, whiteboard.Id]));
        var resource = await ReadAsync<ResourceDetails>(created, HttpStatusCode.Created);

        using var updated = await client.PutAsJsonAsync($"{Api}/resources/{resource.Id}",
            new SaveResourceRequest("Training Desk", ResourceType.Desk, 1, floor.Id, true, [whiteboard.Id, monitor.Id]));
        var filtered = await client.GetFromJsonAsync<PageResult<ResourceDetails>>(
            $"{Api}/resources?officeId={office.Id}&floorId={floor.Id}&type=Desk&minimumCapacity=1&amenityId={monitor.Id}&search=training");

        var details = await ReadAsync<ResourceDetails>(updated, HttpStatusCode.OK);
        Assert.AreEqual(ResourceType.Desk, details.Type);
        Assert.AreEqual(1, details.Capacity);
        Assert.AreEqual(floor.Id, details.FloorId);
        CollectionAssert.AreEquivalent(new[] { whiteboard.Id, monitor.Id }, details.Amenities.Select(item => item.Id).ToArray());
        Assert.AreEqual(resource.Id, filtered?.Items.Single().Id);
    }

    [TestMethod]
    [DataRow("capacity")]
    [DataRow("type")]
    [DataRow("floor")]
    [DataRow("amenity")]
    [DataRow("duplicateAmenity")]
    public async Task ResourceWriteRejectsInvalidValues(string invalidField)
    {
        await SignInAsAsync(WbpRoles.Admin);
        var office = await GetColomboOfficeAsync();
        var floor = await GetFirstFloorAsync(office.Id);
        var amenities = await client.GetFromJsonAsync<PageResult<AmenityDetails>>($"{Api}/amenities");
        var existingAmenity = amenities!.Items.First().Id;
        var request = new SaveResourceRequest("Training Room",
            invalidField == "type" ? (ResourceType)99 : ResourceType.Room,
            invalidField == "capacity" ? 0 : 10,
            invalidField == "floor" ? Guid.NewGuid() : floor.Id,
            true,
            invalidField == "amenity" ? [Guid.NewGuid()] :
            invalidField == "duplicateAmenity" ? [existingAmenity, existingAmenity] : [existingAmenity]);

        using var response = await client.PostAsJsonAsync($"{Api}/resources", request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task DeactivationHidesResourceFromBookingCatalogAndPreservesBookingHistory()
    {
        var admin = await SignInAsAsync(WbpRoles.Admin);
        var employee = await CreateUserAsync(WbpRoles.Employee);
        Guid bookingId;
        Guid resourceId;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            resourceId = await database.Resources.Where(resource => resource.Name == "Lotus").Select(resource => resource.Id).SingleAsync();
            var start = DateTime.UtcNow.AddDays(-2);
            var booking = new Booking
            {
                UserId = employee.Id, ResourceId = resourceId, StartTimeUtc = start,
                EndTimeUtc = start.AddHours(1), Status = BookingStatus.Completed
            };
            database.Bookings.Add(booking);
            await database.SaveChangesAsync();
            bookingId = booking.Id;
        }

        var path = $"{Api}/resources/{resourceId}";
        using var deactivated = await client.PatchAsJsonAsync($"{path}/status", new SetResourceStatusRequest(false));
        var adminView = await client.GetFromJsonAsync<ResourceDetails>(path);
        UseAccessToken((await LoginAsync(employee.Email!)).AccessToken);
        using var employeeDetail = await client.GetAsync(path);
        var employeeList = await client.GetFromJsonAsync<PageResult<ResourceDetails>>($"{Api}/resources?search=Lotus");
        using var noDelete = await client.DeleteAsync(path);
        UseAccessToken(admin.AccessToken);
        using var activated = await client.PatchAsJsonAsync($"{path}/status", new SetResourceStatusRequest(true));

        Assert.AreEqual(HttpStatusCode.NoContent, deactivated.StatusCode);
        Assert.IsFalse(adminView!.IsActive);
        await AssertProblemAsync(employeeDetail, HttpStatusCode.NotFound);
        Assert.AreEqual(0, employeeList?.TotalCount);
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, noDelete.StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, activated.StatusCode);
        await using var verificationScope = host.Services.CreateAsyncScope();
        var verificationDatabase = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.IsTrue(await verificationDatabase.Bookings.AnyAsync(booking => booking.Id == bookingId && booking.ResourceId == resourceId));
        Assert.IsTrue((await client.GetFromJsonAsync<ResourceDetails>(path))!.IsActive);
    }

    [TestMethod]
    public async Task AdminCanAssignAndClearTeamAndFilterUsers()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var employee = await CreateUserAsync(WbpRoles.Employee);
        var teams = await client.GetFromJsonAsync<PageResult<TeamDetails>>($"{Api}/teams?search=development");
        var team = teams!.Items.Single();
        var path = $"{Api}/users/{employee.Id}/team";

        using var invalidTeam = await client.PutAsJsonAsync(path, new SetUserTeamRequest(Guid.NewGuid()));
        using var assigned = await client.PutAsJsonAsync(path, new SetUserTeamRequest(team.Id));
        var filtered = await client.GetFromJsonAsync<PageResult<UserDetails>>(
            $"{Api}/users?role=Employee&teamId={team.Id}&pageSize=1");
        using var cleared = await client.PutAsJsonAsync(path, new SetUserTeamRequest(null));
        var afterClear = await client.GetFromJsonAsync<PageResult<UserDetails>>($"{Api}/users?teamId={team.Id}");

        await AssertProblemAsync(invalidTeam, HttpStatusCode.BadRequest);
        Assert.AreEqual(HttpStatusCode.NoContent, assigned.StatusCode);
        var listedUser = filtered!.Items.Single();
        Assert.AreEqual(employee.Id, listedUser.Id);
        Assert.AreEqual(team.Id, listedUser.TeamId);
        CollectionAssert.AreEqual(new[] { WbpRoles.Employee }, listedUser.Roles.ToArray());
        Assert.AreEqual(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.AreEqual(0, afterClear?.TotalCount);
    }

    [TestMethod]
    public async Task RoleChangeInvalidatesAllOldTokensAndNewLoginGetsNewRole()
    {
        var admin = await SignInAsAsync(WbpRoles.Admin);
        var employee = await CreateUserAsync(WbpRoles.Employee);
        var firstSession = await LoginAsync(employee.Email!);
        var secondSession = await LoginAsync(employee.Email!);

        using var roleChange = await client.PutAsJsonAsync($"{Api}/users/{employee.Id}/role", new SetUserRoleRequest(WbpRoles.Manager));
        UseAccessToken(firstSession.AccessToken);
        using var previousAccess = await client.GetAsync($"{Api}/resources");
        using var firstRefresh = await RefreshAsync(firstSession.Cookie);
        using var secondRefresh = await RefreshAsync(secondSession.Cookie);
        UseAccessToken((await LoginAsync(employee.Email!)).AccessToken);
        using var managerAccess = await client.GetAsync("/test/authorization/manager");
        UseAccessToken(admin.AccessToken);
        var managers = await client.GetFromJsonAsync<PageResult<UserDetails>>($"{Api}/users?role=Manager");

        Assert.AreEqual(HttpStatusCode.NoContent, roleChange.StatusCode);
        await AssertProblemAsync(previousAccess, HttpStatusCode.Unauthorized);
        await AssertProblemAsync(firstRefresh, HttpStatusCode.Unauthorized);
        await AssertProblemAsync(secondRefresh, HttpStatusCode.Unauthorized);
        Assert.AreEqual(HttpStatusCode.NoContent, managerAccess.StatusCode);
        CollectionAssert.AreEqual(new[] { WbpRoles.Manager }, managers!.Items.Single().Roles.ToArray());
    }

    [TestMethod]
    public async Task LastAdministratorCannotBeDemoted()
    {
        var admin = await CreateUserAsync(WbpRoles.Admin);
        UseAccessToken((await LoginAsync(admin.Email!)).AccessToken);

        using var demotion = await client.PutAsJsonAsync($"{Api}/users/{admin.Id}/role", new SetUserRoleRequest(WbpRoles.Employee));
        using var adminAccess = await client.GetAsync($"{Api}/users");

        await AssertProblemAsync(demotion, HttpStatusCode.Conflict);
        Assert.AreEqual(HttpStatusCode.OK, adminAccess.StatusCode);
    }

    [TestMethod]
    public async Task AdminCanUpdatePolicyWithoutChangingRecurrenceLimit()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var original = await client.GetFromJsonAsync<BookingPolicyDetails>($"{Api}/booking-policy");
        var request = new SaveBookingPolicyRequest(120, 360, 15, 3, 8);

        using var updated = await client.PutAsJsonAsync($"{Api}/booking-policy", request);
        var saved = await client.GetFromJsonAsync<BookingPolicyDetails>($"{Api}/booking-policy");

        Assert.AreEqual(HttpStatusCode.OK, updated.StatusCode);
        Assert.IsNotNull(saved);
        Assert.AreEqual(120, saved.MaximumRoomBookingDurationInMinutes);
        Assert.AreEqual(360, saved.MaximumDeskBookingDurationInMinutes);
        Assert.AreEqual(15, saved.MaximumDaysAheadToBook);
        Assert.AreEqual(3, saved.MaximumActiveBookings);
        Assert.AreEqual(8, saved.ApprovalCapacityThreshold);
        Assert.AreEqual(original?.MaximumWeeklyRecurrenceOccurrences, saved.MaximumWeeklyRecurrenceOccurrences);
    }

    [TestMethod]
    public async Task InvalidPolicyIsRejected()
    {
        await SignInAsAsync(WbpRoles.Admin);
        var request = new SaveBookingPolicyRequest(0, 480, 30, 5, -1);

        using var response = await client.PutAsJsonAsync($"{Api}/booking-policy", request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task ConcurrentSelfDemotionsCannotRemoveBothAdministrators()
    {
        var firstAdmin = await CreateUserAsync(WbpRoles.Admin);
        var secondAdmin = await CreateUserAsync(WbpRoles.Admin);
        var firstSession = await LoginAsync(firstAdmin.Email!);
        var secondSession = await LoginAsync(secondAdmin.Email!);
        using var firstRequest = new HttpRequestMessage(HttpMethod.Put, $"{Api}/users/{firstAdmin.Id}/role");
        firstRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", firstSession.AccessToken);
        firstRequest.Content = JsonContent.Create(new SetUserRoleRequest(WbpRoles.Employee));
        using var secondRequest = new HttpRequestMessage(HttpMethod.Put, $"{Api}/users/{secondAdmin.Id}/role");
        secondRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secondSession.AccessToken);
        secondRequest.Content = JsonContent.Create(new SetUserRoleRequest(WbpRoles.Employee));

        var firstDemotion = client.SendAsync(firstRequest);
        var secondDemotion = client.SendAsync(secondRequest);
        using var firstResponse = await firstDemotion;
        using var secondResponse = await secondDemotion;

        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict },
            new[] { firstResponse.StatusCode, secondResponse.StatusCode });
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.HasCount(1, await users.GetUsersInRoleAsync(WbpRoles.Admin));
    }

    [TestMethod]
    public async Task SwaggerDocumentsBearerSecurityOnAdminAndCatalogEndpoints()
    {
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var paths = document.RootElement.GetProperty("paths");
        Assert.IsTrue(paths.GetProperty($"{Api}/users").GetProperty("get")
            .GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.IsTrue(paths.GetProperty($"{Api}/resources").GetProperty("get")
            .GetProperty("security")[0].TryGetProperty("Bearer", out _));
    }


    private async Task<(string AccessToken, string Cookie)> SignInAsAsync(string role)
    {
        var user = await CreateUserAsync(role);
        var session = await LoginAsync(user.Email!);
        UseAccessToken(session.AccessToken);
        return session;
    }

    private async Task<ApplicationUser> CreateUserAsync(string role)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role))
        {
            Assert.IsTrue((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        }
        var email = $"{Guid.NewGuid():N}@wbp.example";
        var user = new ApplicationUser { FullName = $"Test {role}", Email = email, UserName = email };
        Assert.IsTrue((await users.CreateAsync(user, password)).Succeeded);
        Assert.IsTrue((await users.AddToRoleAsync(user, role)).Succeeded);
        return user;
    }

    private async Task<(string AccessToken, string Cookie)> LoginAsync(string email)
    {
        using var response = await client.PostAsJsonAsync($"{Api}/auth/login", new LoginRequest(email, password));
        var tokens = await ReadAsync<AccessTokenResponse>(response, HttpStatusCode.OK);
        return (tokens.AccessToken, response.Headers.GetValues("Set-Cookie").Single().Split(';', 2)[0]);
    }

    private void UseAccessToken(string accessToken) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    private async Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Api}/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private async Task<OfficeDetails> GetColomboOfficeAsync() =>
        (await client.GetFromJsonAsync<PageResult<OfficeDetails>>($"{Api}/offices?search=colombo"))!.Items.Single();

    private async Task<FloorDetails> GetFirstFloorAsync(Guid officeId) =>
        (await client.GetFromJsonAsync<PageResult<FloorDetails>>($"{Api}/floors?officeId={officeId}"))!.Items.First();

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode, await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<T>();
        Assert.IsNotNull(result);
        return result;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
