using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WBP.Infrastructure.Persistence;

namespace WBP.IntegrationTests;

internal sealed class AuthTestHost : WebApplicationFactory<Program>
{
    private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"wbp-auth-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
        builder.UseSetting("Jwt:SigningKey", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                ForeignKeys = true,
                Pooling = false
            }.ToString()));
            services.AddControllers().AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
        });
    }

    public async Task ApplyMigrationsAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.AreEqual(databasePath, database.Database.GetDbConnection().DataSource);
        await database.Database.MigrateAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            File.Delete(databasePath);
            File.Delete(databasePath + "-wal");
            File.Delete(databasePath + "-shm");
        }
    }
}

[ApiController]
[Route("test/authorization")]
public sealed class AuthorizationProbeController : ControllerBase
{
    [HttpGet("manager")]
    [Microsoft.AspNetCore.Authorization.Authorize(Policy = "ManagerAccess")]
    public IActionResult Manager() => NoContent();

    [HttpGet("admin")]
    [Microsoft.AspNetCore.Authorization.Authorize(Policy = "AdminAccess")]
    public IActionResult Admin() => NoContent();
}
