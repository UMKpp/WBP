using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.DataProtection;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Application.Bookings;
using WBP.Application.Notifications;
using WBP.Application.Reports;
using WBP.Infrastructure.Administration;
using WBP.Infrastructure.Bookings;
using WBP.Infrastructure.Notifications;
using WBP.Infrastructure.Reports;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

const string seedDemo = "--seed-demo";
const string seedDemoDesks = "--seed-demo-desks";
const string checkDemoAccounts = "--check-demo-accounts";
const string resetDemoPasswords = "--reset-demo-passwords";
string[] demoCommands = [seedDemo, seedDemoDesks, checkDemoAccounts, resetDemoPasswords];
var requestedDemoCommands = args.Where(argument => demoCommands.Contains(argument)).ToArray();
if (requestedDemoCommands.Length > 1)
{
    throw new InvalidOperationException("Run only one demo account command at a time.");
}
var demoCommand = requestedDemoCommands.SingleOrDefault();
var builder = WebApplication.CreateBuilder(args.Where(argument => !demoCommands.Contains(argument)).ToArray());
if (demoCommand is not null && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Demo account commands are only available in Development.");
}

builder.Services.AddPersistence(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddWbpAuthentication(builder.Configuration);
if (demoCommand is seedDemo or resetDemoPasswords)
{
    builder.Services.AddIdentityCore<ApplicationUser>().AddDefaultTokenProviders();
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
}
builder.Services.AddWbpSwagger();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<IAdministrationService, AdministrationService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IBookingStore, BookingStore>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<INotifications, NotificationStore>();
builder.Services.AddScoped<IBookingReportStore, BookingReportStore>();
builder.Services.AddScoped<BookingReports>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (demoCommand is not null)
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    if (demoCommand != seedDemo)
    {
        var connection = database.Database.GetDbConnection();
        var sqlite = new SqliteConnectionStringBuilder(connection.ConnectionString)
        {
            Mode = demoCommand == checkDemoAccounts ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite
        };
        connection.ConnectionString = sqlite.ToString();
    }

    if (demoCommand == checkDemoAccounts)
    {
        await DemoUserSeed.CheckAsync(database, users, app.Configuration);
    }
    else if (demoCommand == resetDemoPasswords)
    {
        await DemoUserSeed.ResetPasswordsAsync(database, users,
            scope.ServiceProvider.GetRequiredService<RefreshSessions>(), app.Configuration);
    }
    else if (demoCommand == seedDemoDesks)
    {
        await DatabaseSeed.SeedDemoDesksAsync(database);
        Console.WriteLine("Verified five active hot desks per demo floor.");
    }
    else
    {
        await database.Database.MigrateAsync();
        await DemoUserSeed.SeedAsync(database, users,
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>(),
            scope.ServiceProvider.GetRequiredService<RefreshSessions>(), app.Configuration);
        await DatabaseSeed.SeedDemoDesksAsync(database);
    }
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

var localHttpOnly = app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("LocalHttpOnly");
if (!localHttpOnly)
{
    app.UseHttpsRedirection();
}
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
