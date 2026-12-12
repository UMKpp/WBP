using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

var isDemoSeedRequested = args.Contains("--seed-demo", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(argument => argument != "--seed-demo").ToArray());

builder.Services.AddPersistence(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (isDemoSeedRequested)
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Demo users can only be seeded in Development.");
    }

    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await database.Database.MigrateAsync();
    await DemoUserSeed.SeedAsync(
        database,
        scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
        scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>(),
        app.Configuration);
    return;
}

app.MapHealthChecks("/health");

app.Run();

public partial class Program { }
