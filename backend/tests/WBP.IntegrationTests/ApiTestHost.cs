using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using WBP.API.Authentication;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

internal sealed class ApiTestHost : WebApplicationFactory<Program>
{
    internal const string Password = "TestOnly!1234";
    internal const string Auth = "/api/v1/auth";
    internal const string Bookings = "/api/v1/bookings";
    internal const string RefreshCookieName = "__Secure-WbpRefresh";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("wbp-tests-");
    internal string SigningKey { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal TestClock Clock { get; } = new();
    private string DatabasePath => Path.Combine(directory.FullName, "test.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "wbp-tests",
                ["Jwt:Audience"] = "wbp-test-client",
                ["Jwt:SigningKey"] = SigningKey
            }));
        builder.ConfigureServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath, ForeignKeys = true, Pooling = false
            }.ToString()));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    internal async Task MigrateAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.AreEqual(DatabasePath, database.Database.GetDbConnection().DataSource);
        await database.Database.MigrateAsync();
    }

    internal HttpClient CreateApiClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-WBP-CSRF", "1");
        return client;
    }

    internal async Task<ApplicationUser> CreateUserAsync(string email, string role = "Employee", Guid? teamId = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role))
        {
            Assert.IsTrue((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        }
        var user = new ApplicationUser { Email = email, UserName = email, FullName = email, TeamId = teamId };
        Assert.IsTrue((await users.CreateAsync(user, Password)).Succeeded);
        Assert.IsTrue((await users.AddToRoleAsync(user, role)).Succeeded);
        return user;
    }

    internal static async Task<string> LoginAsync(HttpClient client, string email, string password = Password)
    {
        using var response = await client.PostAsJsonAsync(Auth + "/login", new { email, password });
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var token = await response.Content.ReadFromJsonAsync<AccessTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return ReadRefreshCookie(response);
    }

    internal static string ReadRefreshCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith(RefreshCookieName + "=", StringComparison.Ordinal)).Split(';')[0];

    internal static async Task<HttpResponseMessage> SendCookieAsync(HttpClient client, string action, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Auth + "/" + action);
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        directory.Delete(recursive: true);
    }

    internal sealed class TestClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

