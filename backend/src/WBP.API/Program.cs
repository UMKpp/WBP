using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Infrastructure.Administration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

var isDemoSeedRequested = args.Contains("--seed-demo", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(argument => argument != "--seed-demo").ToArray());

builder.Services.AddPersistence(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddWbpAuthentication(builder.Configuration);
builder.Services.AddWbpSwagger();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<IAdministrationService, AdministrationService>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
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

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

public partial class Program { }
