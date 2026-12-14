using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Identity;

public static class DemoUserSeed
{
    private static readonly (string Id, string Key, string FullName, string Role)[] Accounts =
    {
        (Id: "21349e9a-af12-4843-ba67-6d251d1cc801", Key: "Admin", FullName: "Demo Admin", Role: "Admin"),
        (Id: "21349e9a-af12-4843-ba67-6d251d1cc802", Key: "Manager", FullName: "Demo Manager", Role: "Manager"),
        (Id: "21349e9a-af12-4843-ba67-6d251d1cc803", Key: "Employee1", FullName: "Demo Employee One", Role: "Employee"),
        (Id: "21349e9a-af12-4843-ba67-6d251d1cc804", Key: "Employee2", FullName: "Demo Employee Two", Role: "Employee")
    };

    public static async Task SeedAsync(
        ApplicationDbContext database,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        IConfiguration configuration)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        var team = await database.Teams.SingleAsync(team => team.Id == DatabaseSeed.DevelopmentTeamId);

        foreach (var account in Accounts)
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

                var email = DemoEmail(account.Key);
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

    public static async Task CheckAsync(ApplicationDbContext database, UserManager<ApplicationUser> users,
        IConfiguration configuration)
    {
        Console.WriteLine($"SQLite database: {database.Database.GetDbConnection().DataSource}");
        var developmentTeam = await database.Teams.FindAsync(DatabaseSeed.DevelopmentTeamId);
        foreach (var account in Accounts)
        {
            var email = DemoEmail(account.Key);
            var user = await users.FindByIdAsync(account.Id);
            var passwordKey = $"DemoUsers:{account.Key}:Password";
            var password = configuration[passwordKey];
            var source = configuration is IConfigurationRoot root
                ? root.Providers.Reverse().FirstOrDefault(provider => provider.TryGet(passwordKey, out _))?.GetType().Name
                : null;
            var configured = string.IsNullOrWhiteSpace(password) ? "missing" : $"set via {source ?? "configuration"}";
            if (user is null)
            {
                var otherUser = await users.FindByEmailAsync(email);
                Console.WriteLine($"{email}: seeded account missing; email in use by a different account: {otherUser is not null}; credential {configured}.");
                continue;
            }

            var roles = await users.GetRolesAsync(user);
            var team = user.TeamId is Guid teamId ? await database.Teams.FindAsync(teamId) : null;
            var matches = password is not null && user.PasswordHash is not null &&
                users.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
            var passwordStatus = string.IsNullOrWhiteSpace(password) ? "not checked" : matches ? "matches" : "does not match";
            Console.WriteLine($"{email}: email matches: {IsDemoIdentity(user, account.Key)}; roles: {string.Join(", ", roles)}; team: {team?.Name ?? "none"}; locked out: {await users.IsLockedOutAsync(user)}; credential {configured}; password {passwordStatus}.");
        }

        var managerMatches = developmentTeam?.ManagerId == Guid.Parse(Accounts.Single(account => account.Key == "Manager").Id);
        Console.WriteLine($"Development team is managed by the demo Manager: {managerMatches}.");
    }

    public static async Task ResetPasswordsAsync(ApplicationDbContext database, UserManager<ApplicationUser> users,
        RefreshSessions sessions, IConfiguration configuration)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        var nowUtc = DateTime.UtcNow;
        foreach (var account in Accounts)
        {
            var user = await users.FindByIdAsync(account.Id);
            if (user is null || !IsDemoIdentity(user, account.Key))
            {
                throw new InvalidOperationException($"Expected demo identity {DemoEmail(account.Key)} is missing. Check the database and seed missing demo accounts first.");
            }

            var passwordKey = $"DemoUsers:{account.Key}:Password";
            var password = configuration[passwordKey];
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException($"Configure {passwordKey} before resetting demo passwords.");
            }

            var resetToken = await users.GeneratePasswordResetTokenAsync(user);
            RequireSuccess(await users.ResetPasswordAsync(user, resetToken, password), account.Key);
            RequireSuccess(await users.ResetAccessFailedCountAsync(user), account.Key);
            if (await users.GetLockoutEnabledAsync(user))
            {
                RequireSuccess(await users.SetLockoutEndDateAsync(user, null), account.Key);
            }
            await sessions.RevokeAllAsync(user.Id, nowUtc, CancellationToken.None);
        }

        await transaction.CommitAsync();
        Console.WriteLine($"Reset four demo passwords and revoked their refresh sessions in {database.Database.GetDbConnection().DataSource}.");
    }

    private static string DemoEmail(string accountKey) => $"{accountKey.ToLowerInvariant()}@wbp.example";

    private static bool IsDemoIdentity(ApplicationUser user, string accountKey) =>
        string.Equals(user.Email, DemoEmail(accountKey), StringComparison.OrdinalIgnoreCase);

    private static void RequireSuccess(IdentityResult result, string accountKey)
    {
        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Demo account {accountKey} could not be configured ({errorCodes}).");
        }
    }
}
