using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Identity;

public static class DemoUserSeed
{
    public static async Task SeedAsync(
        ApplicationDbContext database,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        IConfiguration configuration)
    {
        var accounts = new[]
        {
            (Id: "21349e9a-af12-4843-ba67-6d251d1cc801", Key: "Admin", FullName: "Demo Admin", Role: "Admin"),
            (Id: "21349e9a-af12-4843-ba67-6d251d1cc802", Key: "Manager", FullName: "Demo Manager", Role: "Manager"),
            (Id: "21349e9a-af12-4843-ba67-6d251d1cc803", Key: "Employee1", FullName: "Demo Employee One", Role: "Employee"),
            (Id: "21349e9a-af12-4843-ba67-6d251d1cc804", Key: "Employee2", FullName: "Demo Employee Two", Role: "Employee")
        };

        await using var transaction = await database.Database.BeginTransactionAsync();
        var team = await database.Teams.SingleAsync(team => team.Id == DatabaseSeed.DevelopmentTeamId);

        foreach (var account in accounts)
        {
            if (!await roles.RoleExistsAsync(account.Role))
            {
                RequireSuccess(await roles.CreateAsync(new IdentityRole<Guid>(account.Role)), account.Key);
            }

            var user = await users.FindByIdAsync(account.Id);
            if (user is null)
            {
                var passwordKey = $"DemoUsers:{account.Key}:Password";
                var password = configuration[passwordKey];
                if (string.IsNullOrWhiteSpace(password))
                {
                    throw new InvalidOperationException($"Set {passwordKey} before seeding demo users.");
                }

                var email = $"{account.Key.ToLowerInvariant()}@wbp.example";
                user = new ApplicationUser
                {
                    Id = Guid.Parse(account.Id),
                    FullName = account.FullName,
                    UserName = email,
                    Email = email,
                    TeamId = account.Role == "Admin" ? null : team.Id
                };
                RequireSuccess(await users.CreateAsync(user, password), account.Key);
            }

            if (!await users.IsInRoleAsync(user, account.Role))
            {
                RequireSuccess(await users.AddToRoleAsync(user, account.Role), account.Key);
            }

            if (account.Role == "Manager")
            {
                team.ManagerId ??= user.Id;
            }
        }

        await database.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static void RequireSuccess(IdentityResult result, string accountKey)
    {
        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Demo account {accountKey} could not be seeded ({errorCodes}).");
        }
    }
}
