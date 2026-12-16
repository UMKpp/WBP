using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Persistence;
using static WBP.IntegrationTests.ApiTestHost;

namespace WBP.IntegrationTests;

[TestClass]
public sealed class AdministrationTests
{
    [TestMethod]
    public async Task DeactivateResource_HidesItFromEmployeesAndKeepsItVisibleToAdmins()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var admin = await host.CreateUserAsync("admin@example.test", WbpRoles.Admin);
        var employee = await host.CreateUserAsync("employee@example.test");
        using var adminClient = host.CreateApiClient();
        using var employeeClient = host.CreateApiClient();
        await LoginAsync(adminClient, admin.Email!);
        await LoginAsync(employeeClient, employee.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var floor = await database.Floors.FirstAsync();
        var amenity = await database.Amenities.FirstAsync();
        const string resources = "/api/v1/resources";
        var request = new SaveResourceRequest("Test desk", ResourceType.Desk, 1, floor.Id, true, [amenity.Id]);

        using var denied = await employeeClient.PostAsJsonAsync(resources, request);
        using var invalid = await adminClient.PostAsJsonAsync(resources, request with { FloorId = Guid.NewGuid() });
        using var created = await adminClient.PostAsJsonAsync(resources, request);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var resource = await created.Content.ReadFromJsonAsync<ResourceDetails>();
        var url = $"{resources}/{resource!.Id}";
        using var deactivated = await adminClient.PatchAsJsonAsync(url + "/status", new SetResourceStatusRequest(false));
        using var hidden = await employeeClient.GetAsync(url);
        var inactive = await adminClient.GetFromJsonAsync<PageResult<ResourceDetails>>(
            $"{resources}?officeId={floor.OfficeId}&floorId={floor.Id}&type=Desk&minimumCapacity=1&amenityId={amenity.Id}&isActive=false&search=Test%20desk");

        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, deactivated.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.AreEqual(resource.Id, inactive!.Items.Single().Id);
        Assert.IsFalse(inactive.Items.Single().IsActive);
    }

    [TestMethod]
    public async Task RoleChanges_ProtectLastAdminAndInvalidateOutdatedSessions()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var admin = await host.CreateUserAsync("admin@example.test", WbpRoles.Admin);
        var manager = await host.CreateUserAsync("manager@example.test", WbpRoles.Manager, DatabaseSeed.DevelopmentTeamId);
        using var adminClient = host.CreateApiClient();
        using var managerClient = host.CreateApiClient();
        await LoginAsync(adminClient, admin.Email!);
        var refreshCookie = await LoginAsync(managerClient, manager.Email!);
        var employeeRole = new SetUserRoleRequest(WbpRoles.Employee);

        using var lastAdmin = await adminClient.PutAsJsonAsync($"/api/v1/users/{admin.Id}/role", employeeRole);
        using var changed = await adminClient.PutAsJsonAsync($"/api/v1/users/{manager.Id}/role", employeeRole);
        using var staleAccess = await managerClient.GetAsync("/api/v1/manager/bookings");
        using var staleRefresh = await SendCookieAsync(managerClient, "refresh", refreshCookie);
        await LoginAsync(managerClient, manager.Email!);
        using var forbidden = await managerClient.GetAsync("/api/v1/manager/bookings");

        Assert.AreEqual(HttpStatusCode.Conflict, lastAdmin.StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, staleAccess.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, staleRefresh.StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [TestMethod]
    public async Task Delete_ProtectsUsersAndResourcesWithBookingHistory()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        var admin = await host.CreateUserAsync("admin@example.test", WbpRoles.Admin);
        var employee = await host.CreateUserAsync("employee@example.test");
        using var client = host.CreateApiClient();
        await LoginAsync(client, admin.Email!);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var desk = await database.Resources.FirstAsync(resource => resource.Type == ResourceType.Desk);
        var start = host.Clock.Now.UtcDateTime.AddDays(-1);
        var booking = new Booking
        {
            Id = Guid.NewGuid(), ResourceId = desk.Id, UserId = employee.Id, Status = BookingStatus.Completed,
            StartTimeUtc = start, EndTimeUtc = start.AddHours(1)
        };
        database.Add(booking);
        await database.SaveChangesAsync();

        using var deleteUser = await client.DeleteAsync($"/api/v1/users/{employee.Id}");
        using var deleteResource = await client.DeleteAsync($"/api/v1/resources/{desk.Id}");

        Assert.AreEqual(HttpStatusCode.Conflict, deleteUser.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, deleteResource.StatusCode);
        Assert.IsTrue(await database.Bookings.AnyAsync(item => item.Id == booking.Id));
    }
}

