using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WBP.API.Authentication;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

[TestClass]
public class AuthenticationTests
{
    private const string AuthPath = "/api/v1/auth";
    private const string Email = "employee@wbp.example";
    private const string CookieName = "__Secure-WbpRefresh";
    private readonly string password = $"Aa1!{Guid.NewGuid():N}"[..12];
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
    public async Task RegistrationAssignsOnlyEmployeeEvenWhenAdminIsRequested()
    {
        var registration = new { FullName = "Demo Employee", Email, Password = password, Role = "Admin" };

        using var response = await client.PostAsJsonAsync($"{AuthPath}/register", registration);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(Email);
        Assert.IsNotNull(user);
        CollectionAssert.AreEqual(new[] { "Employee" }, (await users.GetRolesAsync(user)).ToArray());
        Assert.IsTrue(await users.CheckPasswordAsync(user, password));
    }

    [TestMethod]
    public async Task DuplicateEmailIsRejectedRegardlessOfCase()
    {
        await RegisterAsync();

        using var response = await client.PostAsJsonAsync($"{AuthPath}/register",
            new RegisterRequest("Another Employee", Email.ToUpperInvariant(), password));

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task RegistrationRejectsInvalidInput()
    {
        var registration = new RegisterRequest("", "invalid-email", "short");

        using var response = await client.PostAsJsonAsync($"{AuthPath}/register", registration);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task LoginReturnsAccessTokenAndStoresOnlyRefreshHash()
    {
        await RegisterAsync();

        var session = await LoginAsync();

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.AreEqual(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
        Assert.AreEqual("Employee", jwt.Claims.Single(claim => claim.Type == "role").Value);
        StringAssert.Contains(session.SetCookieHeader, "httponly");
        StringAssert.Contains(session.SetCookieHeader, "secure");
        StringAssert.Contains(session.SetCookieHeader, "samesite=strict");
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await database.RefreshTokens.SingleAsync();
        var rawToken = session.Cookie[(CookieName.Length + 1)..];
        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))), stored.TokenHash);
        Assert.AreEqual(TimeSpan.FromDays(7), stored.ExpiresAtUtc - stored.CreatedAtUtc);
    }

    [TestMethod]
    public async Task LoginRejectsWrongPassword()
    {
        await RegisterAsync();

        using var response = await client.PostAsJsonAsync($"{AuthPath}/login", new LoginRequest(Email, "wrong password"));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.IsFalse(response.Headers.Contains("Set-Cookie"));
    }

    [TestMethod]
    public async Task RefreshRotationRevokesOldTokenAndAllowsReplacement()
    {
        await RegisterAsync();
        var original = await LoginAsync();

        using var refreshed = await PostWithCookieAsync("refresh", original.Cookie);
        var replacementCookie = GetRefreshCookie(refreshed);

        Assert.AreEqual(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.AreNotEqual(original.Cookie, replacementCookie);
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var revoked = await database.RefreshTokens.Include(token => token.ReplacedByToken)
            .SingleAsync(token => token.RevokedAtUtc != null);
        Assert.IsNotNull(revoked.ReplacedByToken);
        using var nextRefresh = await PostWithCookieAsync("refresh", replacementCookie);
        Assert.AreEqual(HttpStatusCode.OK, nextRefresh.StatusCode);
    }

    [TestMethod]
    public async Task ReplayingRotatedTokenRevokesReplacement()
    {
        await RegisterAsync();
        var original = await LoginAsync();
        using var rotation = await PostWithCookieAsync("refresh", original.Cookie);
        var replacementCookie = GetRefreshCookie(rotation);

        using var replay = await PostWithCookieAsync("refresh", original.Cookie);
        using var rejectedReplacement = await PostWithCookieAsync("refresh", replacementCookie);

        await AssertProblemAsync(replay, HttpStatusCode.Unauthorized);
        await AssertProblemAsync(rejectedReplacement, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task ExpiredRefreshTokenIsRejected()
    {
        await RegisterAsync();
        var session = await LoginAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var token = await database.RefreshTokens.SingleAsync();
        token.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);
        await database.SaveChangesAsync();

        using var response = await PostWithCookieAsync("refresh", session.Cookie);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task LogoutClearsCookieAndRevokesRefreshToken()
    {
        await RegisterAsync();
        var session = await LoginAsync();

        using var logout = await PostWithCookieAsync("logout", session.Cookie);
        using var refresh = await PostWithCookieAsync("refresh", session.Cookie);

        Assert.AreEqual(HttpStatusCode.NoContent, logout.StatusCode);
        StringAssert.StartsWith(logout.Headers.GetValues("Set-Cookie").Single(), $"{CookieName}=;");
        await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task PasswordChangeRevokesAllRefreshSessionsAndOldAccessToken()
    {
        await RegisterAsync();
        var firstSession = await LoginAsync();
        var secondSession = await LoginAsync();
        var newPassword = $"Bb2!{Guid.NewGuid():N}"[..12];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", firstSession.AccessToken);

        using var passwordChange = await client.PostAsJsonAsync($"{AuthPath}/change-password",
            new ChangePasswordRequest(password, newPassword));

        Assert.AreEqual(HttpStatusCode.NoContent, passwordChange.StatusCode);
        using var staleAccess = await client.PostAsJsonAsync($"{AuthPath}/change-password",
            new ChangePasswordRequest(newPassword, password));
        await AssertProblemAsync(staleAccess, HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = null;
        using var firstRefresh = await PostWithCookieAsync("refresh", firstSession.Cookie);
        using var secondRefresh = await PostWithCookieAsync("refresh", secondSession.Cookie);
        await AssertProblemAsync(firstRefresh, HttpStatusCode.Unauthorized);
        await AssertProblemAsync(secondRefresh, HttpStatusCode.Unauthorized);
        using var oldLogin = await client.PostAsJsonAsync($"{AuthPath}/login", new LoginRequest(Email, password));
        await AssertProblemAsync(oldLogin, HttpStatusCode.Unauthorized);
        using var newLogin = await client.PostAsJsonAsync($"{AuthPath}/login", new LoginRequest(Email, newPassword));
        Assert.AreEqual(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [TestMethod]
    public async Task MissingBearerTokenIsUnauthorized()
    {
        var changePassword = new ChangePasswordRequest(password, $"{password}new");

        using var response = await client.PostAsJsonAsync($"{AuthPath}/change-password", changePassword);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    [DataRow("Employee", "manager", HttpStatusCode.Forbidden)]
    [DataRow("Employee", "admin", HttpStatusCode.Forbidden)]
    [DataRow("Manager", "manager", HttpStatusCode.NoContent)]
    [DataRow("Manager", "admin", HttpStatusCode.Forbidden)]
    [DataRow("Admin", "admin", HttpStatusCode.NoContent)]
    public async Task RolePolicyControlsAccess(string role, string route, HttpStatusCode expectedStatus)
    {
        await RegisterAsync();
        if (role != "Employee")
        {
            await using var scope = host.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            Assert.IsTrue((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
            var user = await users.FindByEmailAsync(Email);
            Assert.IsNotNull(user);
            Assert.IsTrue((await users.RemoveFromRoleAsync(user, "Employee")).Succeeded);
            Assert.IsTrue((await users.AddToRoleAsync(user, role)).Succeeded);
        }
        var session = await LoginAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        using var response = await client.GetAsync($"/test/authorization/{route}");

        Assert.AreEqual(expectedStatus, response.StatusCode);
        if (expectedStatus == HttpStatusCode.Forbidden)
        {
            await AssertProblemAsync(response, expectedStatus);
        }
    }

    [TestMethod]
    [DataRow("login")]
    [DataRow("refresh")]
    [DataRow("logout")]
    public async Task CookieEndpointsRequireCsrfHeader(string endpoint)
    {
        client.DefaultRequestHeaders.Remove("X-WBP-CSRF");

        using var response = await client.PostAsync($"{AuthPath}/{endpoint}", null);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    [DataRow("https://localhost:5173", true)]
    [DataRow("https://untrusted.example", false)]
    public async Task CorsAllowsCredentialedRequestsOnlyFromConfiguredOrigin(string origin, bool isAllowed)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, $"{AuthPath}/refresh");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "x-wbp-csrf");

        using var response = await client.SendAsync(request);

        Assert.AreEqual(isAllowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.AreEqual(isAllowed, response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [TestMethod]
    public async Task ConcurrentRefreshRequestsCannotBothRotateTheSameToken()
    {
        await RegisterAsync();
        var session = await LoginAsync();

        var firstRequest = PostWithCookieAsync("refresh", session.Cookie);
        var secondRequest = PostWithCookieAsync("refresh", session.Cookie);
        using var firstResponse = await firstRequest;
        using var secondResponse = await secondRequest;

        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized },
            new[] { firstResponse.StatusCode, secondResponse.StatusCode });
        var successfulResponse = firstResponse.IsSuccessStatusCode ? firstResponse : secondResponse;
        using var replayedSession = await PostWithCookieAsync("refresh", GetRefreshCookie(successfulResponse));
        await AssertProblemAsync(replayedSession, HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task OpenApiDescribesBearerAndCsrfRequirements()
    {
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var swagger = document.RootElement;
        var bearer = swagger.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.AreEqual("bearer", bearer.GetProperty("scheme").GetString());
        var paths = swagger.GetProperty("paths");
        var refreshParameters = paths.GetProperty($"{AuthPath}/refresh").GetProperty("post").GetProperty("parameters");
        Assert.IsTrue(refreshParameters.EnumerateArray().Any(parameter =>
            parameter.GetProperty("name").GetString() == "X-WBP-CSRF" && parameter.GetProperty("required").GetBoolean()));
        var changePasswordSecurity = paths.GetProperty($"{AuthPath}/change-password").GetProperty("post").GetProperty("security");
        Assert.IsTrue(changePasswordSecurity[0].TryGetProperty("Bearer", out _));
    }


    [TestMethod]
    [DataRow("signature")]
    [DataRow("issuer")]
    [DataRow("audience")]
    [DataRow("expiry")]
    public async Task InvalidBearerTokenIsRejected(string invalidField)
    {
        await RegisterAsync();
        var session = await LoginAsync();
        var original = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        var settings = host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<JwtSettings>>().Value;
        var signingKey = invalidField == "signature" ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(settings.SigningKey);
        var nowUtc = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            invalidField == "issuer" ? "untrusted-issuer" : settings.Issuer,
            invalidField == "audience" ? "other-audience" : settings.Audience,
            original.Claims.Where(claim => claim.Type is "sub" or "role" or "security_stamp_hash"),
            notBefore: nowUtc.AddMinutes(-2),
            expires: invalidField == "expiry" ? nowUtc.AddMinutes(-1) : nowUtc.AddMinutes(1),
            signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(signingKey),
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", new JwtSecurityTokenHandler().WriteToken(token));

        using var response = await client.PostAsJsonAsync($"{AuthPath}/change-password",
            new ChangePasswordRequest(password, $"{password}new"));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }


    [TestMethod]
    [DataRow("Aa1!bcd", false)]
    [DataRow("Aa1!bcdefghij", false)]
    [DataRow("aa1!bcde", false)]
    [DataRow("AA1!BCDE", false)]
    [DataRow("Aaa!bcde", false)]
    [DataRow("Aa1abcde", false)]
    [DataRow("Aa1!bcde", true)]
    [DataRow("Aa1!bcdefghi", true)]
    public async Task RegistrationAndPasswordChangeApplyTheSamePolicy(string newPassword, bool isValid)
    {
        await RegisterAsync();
        var session = await LoginAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        using var registration = await client.PostAsJsonAsync($"{AuthPath}/register",
            new RegisterRequest("Second Employee", "second@wbp.example", newPassword));
        using var passwordChange = await client.PostAsJsonAsync($"{AuthPath}/change-password",
            new ChangePasswordRequest(password, newPassword));

        if (isValid)
        {
            Assert.AreEqual(HttpStatusCode.Created, registration.StatusCode);
            Assert.AreEqual(HttpStatusCode.NoContent, passwordChange.StatusCode);
        }
        else
        {
            await AssertProblemAsync(registration, HttpStatusCode.BadRequest);
            await AssertProblemAsync(passwordChange, HttpStatusCode.BadRequest);
        }
    }

    [TestMethod]
    public async Task LoginAcceptsAnExistingPasswordLongerThanTheNewLimit()
    {
        var legacyPassword = $"Aa1!{Guid.NewGuid():N}";
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = Email, Email = Email, FullName = "Existing Employee" };
        user.PasswordHash = users.PasswordHasher.HashPassword(user, legacyPassword);
        Assert.IsTrue((await users.CreateAsync(user)).Succeeded);

        using var login = await client.PostAsJsonAsync($"{AuthPath}/login", new LoginRequest(Email, legacyPassword));

        Assert.AreEqual(HttpStatusCode.OK, login.StatusCode);
    }

    private async Task RegisterAsync()
    {
        using var response = await client.PostAsJsonAsync($"{AuthPath}/register",
            new RegisterRequest("Demo Employee", Email, password));
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task<(string AccessToken, string Cookie, string SetCookieHeader)> LoginAsync()
    {
        using var response = await client.PostAsJsonAsync($"{AuthPath}/login", new LoginRequest(Email, password));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<AccessTokenResponse>();
        Assert.IsNotNull(tokens);
        return (tokens.AccessToken, GetRefreshCookie(response), response.Headers.GetValues("Set-Cookie").Single());
    }

    private static string GetRefreshCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single().Split(';', 2)[0];

    private async Task<HttpResponseMessage> PostWithCookieAsync(string endpoint, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{AuthPath}/{endpoint}");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.AreEqual((int)expectedStatus, problem?.Status);
    }
}
