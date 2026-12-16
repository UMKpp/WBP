using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using WBP.API.Authentication;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;
using static WBP.IntegrationTests.ApiTestHost;

namespace WBP.IntegrationTests;

[TestClass]
public sealed class AuthenticationTests
{
    private const string Email = "employee@example.test";
    private const string NewPassword = "Changed!1234";

    [TestMethod]
    public async Task Registration_AssignsEmployeeAndRejectsInvalidOrDuplicateAccounts()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        using var client = host.CreateApiClient();
        var registration = new { email = Email, fullName = "Test Employee", password = Password, role = "Admin" };

        using var invalid = await client.PostAsJsonAsync(Auth + "/register", registration with { password = "weak" });
        using var created = await client.PostAsJsonAsync(Auth + "/register", registration);
        using var duplicate = await client.PostAsJsonAsync(Auth + "/register", registration);

        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, duplicate.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(Email);
        Assert.IsNotNull(user);
        Assert.AreEqual(DatabaseSeed.DevelopmentTeamId, user.TeamId);
        CollectionAssert.AreEqual(new[] { "Employee" }, (await users.GetRolesAsync(user)).ToArray());
        Assert.IsFalse(string.IsNullOrEmpty(user.PasswordHash));
        Assert.AreNotEqual(Password, user.PasswordHash);
    }

    [TestMethod]
    public async Task Login_RejectsBadPasswordAndIssuesAccessTokenAndSecureCookie()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        using var client = host.CreateApiClient();

        using var denied = await client.PostAsJsonAsync(Auth + "/login", new { email = Email, password = "wrong" });
        using var login = await client.PostAsJsonAsync(Auth + "/login", new { email = Email, password = Password });

        Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.IsFalse(denied.Headers.Contains("Set-Cookie"));
        Assert.AreEqual(HttpStatusCode.OK, login.StatusCode);
        var access = await login.Content.ReadFromJsonAsync<AccessTokenResponse>();
        Assert.IsNotNull(access);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.AccessToken);
        Assert.AreEqual(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
        var header = login.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        StringAssert.Contains(header, "; secure");
        StringAssert.Contains(header, "; httponly");
        StringAssert.Contains(header, "; samesite=strict");
        var rawToken = ReadRefreshCookie(login)[(RefreshCookieName.Length + 1)..];
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await database.RefreshTokens.SingleAsync();
        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))), saved.TokenHash);
        Assert.AreEqual(TimeSpan.FromDays(7), saved.ExpiresAtUtc - saved.CreatedAtUtc);
    }

    [TestMethod]
    public async Task ProtectedEndpoint_RequiresValidJwtAndAdminRole()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        await host.CreateUserAsync("admin@example.test", "Admin");
        using var client = host.CreateApiClient();
        const string adminEndpoint = "/api/v1/admin/bookings/upcoming";
        using var missing = await client.GetAsync(adminEndpoint);
        await LoginAsync(client, Email);
        using var forbidden = await client.GetAsync(adminEndpoint);
        await LoginAsync(client, "admin@example.test");
        using var allowed = await client.GetAsync(adminEndpoint);

        Assert.AreEqual(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);

        var handler = new JwtSecurityTokenHandler();
        var original = handler.ReadJwtToken(client.DefaultRequestHeaders.Authorization!.Parameter);
        var claims = original.Claims.Where(claim => claim.Type is not
            ("iss" or "aud" or "nbf" or "exp" or "iat"));
        var now = DateTime.UtcNow;
        foreach (var (issuer, audience, key, expiration) in new[]
        {
            ("incorrect", original.Audiences.Single(), host.SigningKey, now.AddMinutes(5)),
            (original.Issuer, "incorrect", host.SigningKey, now.AddMinutes(5)),
            (original.Issuer, original.Audiences.Single(), new string('x', 64), now.AddMinutes(5)),
            (original.Issuer, original.Audiences.Single(), host.SigningKey, now.AddMinutes(-10))
        })
        {
            var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256);
            var invalid = new JwtSecurityToken(issuer, audience, claims, now.AddMinutes(-20), expiration, credentials);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", handler.WriteToken(invalid));
            using var denied = await client.GetAsync(adminEndpoint);
            Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
    }

    [TestMethod]
    public async Task Refresh_RotatesTokenAndRejectsReplayAndReplacement()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        using var client = host.CreateApiClient();
        var original = await LoginAsync(client, Email);
        using var noCsrfClient = host.CreateApiClient();
        noCsrfClient.DefaultRequestHeaders.Remove("X-WBP-CSRF");

        using var noCsrf = await SendCookieAsync(noCsrfClient, "refresh", original);
        using var refresh = await SendCookieAsync(client, "refresh", original);
        Assert.AreEqual(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, refresh.StatusCode);
        var replacement = ReadRefreshCookie(refresh);
        Assert.AreNotEqual(original, replacement);
        using var replay = await SendCookieAsync(client, "refresh", original);
        using var revoked = await SendCookieAsync(client, "refresh", replacement);

        Assert.AreEqual(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, revoked.StatusCode);
    }

    [TestMethod]
    public async Task Refresh_RejectsExpiredToken()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        using var client = host.CreateApiClient();
        var cookie = await LoginAsync(client, Email);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var token = await database.RefreshTokens.SingleAsync();
        token.CreatedAtUtc = DateTime.UtcNow.AddDays(-8);
        token.ExpiresAtUtc = token.CreatedAtUtc.AddDays(7);
        await database.SaveChangesAsync();

        using var refresh = await SendCookieAsync(client, "refresh", cookie);

        Assert.AreEqual(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [TestMethod]
    public async Task Logout_RevokesRefreshSession()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        using var client = host.CreateApiClient();
        var cookie = await LoginAsync(client, Email);

        using var logout = await SendCookieAsync(client, "logout", cookie);
        using var refresh = await SendCookieAsync(client, "refresh", cookie);

        Assert.AreEqual(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.AreEqual(RefreshCookieName + "=", ReadRefreshCookie(logout));
        Assert.AreEqual(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [TestMethod]
    public async Task ChangePassword_ValidatesNewPasswordAndInvalidatesSessions()
    {
        await using var host = new ApiTestHost();
        await host.MigrateAsync();
        await host.CreateUserAsync(Email);
        using var client = host.CreateApiClient();
        var cookie = await LoginAsync(client, Email);

        using var invalid = await client.PostAsJsonAsync(Auth + "/change-password",
            new { currentPassword = Password, newPassword = "weak" });
        using var changed = await client.PostAsJsonAsync(Auth + "/change-password",
            new { currentPassword = Password, newPassword = NewPassword });
        using var staleAccess = await client.GetAsync(Bookings);
        using var staleRefresh = await SendCookieAsync(client, "refresh", cookie);
        using var oldPassword = await client.PostAsJsonAsync(Auth + "/login", new { email = Email, password = Password });

        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, staleAccess.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, staleRefresh.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        await LoginAsync(client, Email, NewPassword);
    }
}

