using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Identity;

public static class DemoUserSeed
{
    private static readonly (string Id, string Key, string FullName, string Email, string Role)[] Accounts =
    {
        ("21349e9a-af12-4843-ba67-6d251d1cc801", "Admin", "Maheshika Kuruppu", "admin1@wbp.com", "Admin"),
        ("21349e9a-af12-4843-ba67-6d251d1cc802", "Manager", "Kalpani Rajapaksha", "man111@wbp.com", "Manager"),
        ("21349e9a-af12-4843-ba67-6d251d1cc803", "Employee1", "Kumara De Silva", "emp1@wbp.com", "Employee"),
        ("21349e9a-af12-4843-ba67-6d251d1cc804", "Employee2", "Gamunu Perera", "emp2@wbp.com", "Employee")
    };

    public static async Task SeedAsync(
        ApplicationDbContext database,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        RefreshSessions sessions,
        IConfiguration configuration)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        var team = await database.Teams.SingleAsync(team => team.Id == DatabaseSeed.DevelopmentTeamId);
        var managerId = Guid.Parse(Accounts.Single(account => account.Key == "Manager").Id);
        if ((team.ManagerId is Guid currentManagerId && currentManagerId != managerId) ||
            await database.Teams.AnyAsync(otherTeam => otherTeam.Id != team.Id && otherTeam.ManagerId == managerId))
        {
            throw new InvalidOperationException("The Development or demo Manager assignment conflicts with an existing team manager assignment.");
        }

        foreach (var account in Accounts)
        {
            var userId = Guid.Parse(account.Id);
            var user = await users.FindByIdAsync(account.Id);
            var emailOwner = await users.FindByEmailAsync(account.Email);
            var usernameOwner = await users.FindByNameAsync(account.Email);
            if ((emailOwner is not null && emailOwner.Id != userId) ||
                (usernameOwner is not null && usernameOwner.Id != userId) ||
                (user is not null && !IsDemoIdentity(user, account.Email) &&
                    !IsDemoIdentity(user, $"{account.Key.ToLowerInvariant()}@wbp.example")))
            {
                throw new InvalidOperationException($"Demo account {account.Key} conflicts with an existing identity.");
            }

            if (user is not null && ((account.Role != "Admin" && user.TeamId is Guid teamId && teamId != team.Id) ||
                (await users.GetRolesAsync(user)).Any(role => role != account.Role)))
            {
                throw new InvalidOperationException($"Demo account {account.Key} has an existing team or role assignment that needs review.");
            }

            var password = configuration[$"DemoUsers:{account.Key}:Password"];
            if (string.IsNullOrWhiteSpace(password))
            {
                if (user is null)
                {
                    GetConfiguredPassword(configuration, account.Key);
                }
                continue;
            }
            var passwordOwner = user ?? new ApplicationUser { FullName = account.FullName };
            foreach (var validator in users.PasswordValidators)
            {
                RequireSuccess(await validator.ValidateAsync(users, passwordOwner, password), account.Key);
            }
        }

        foreach (var account in Accounts)
        {
            if (!await roles.RoleExistsAsync(account.Role))
            {
                RequireSuccess(await roles.CreateAsync(new IdentityRole<Guid>(account.Role)), account.Key);
            }

            var user = await users.FindByIdAsync(account.Id);
            var password = configuration[$"DemoUsers:{account.Key}:Password"];
            if (user is null)
            {
                user = new ApplicationUser
                {
                    Id = Guid.Parse(account.Id),
                    FullName = account.FullName,
                    UserName = account.Email,
                    Email = account.Email,
                    TeamId = account.Role == "Admin" ? null : team.Id
                };
                RequireSuccess(await users.CreateAsync(user, password!), account.Key);
            }
            else
            {
                if (user.FullName != account.FullName || user.Email != account.Email ||
                    user.UserName != account.Email || (account.Role != "Admin" && user.TeamId != team.Id))
                {
                    user.FullName = account.FullName;
                    user.Email = account.Email;
                    user.UserName = account.Email;
                    if (account.Role != "Admin")
                    {
                        user.TeamId = team.Id;
                    }
                    RequireSuccess(await users.UpdateAsync(user), account.Key);
                }

                if (!string.IsNullOrWhiteSpace(password) &&
                    (!await users.CheckPasswordAsync(user, password) || await users.IsLockedOutAsync(user)))
                {
                    await ResetPasswordAsync(users, sessions, user, password, account.Key);
                }
            }

            if (!await users.IsInRoleAsync(user, account.Role))
            {
                RequireSuccess(await users.AddToRoleAsync(user, account.Role), account.Key);
            }
        }

        team.ManagerId = managerId;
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
            var email = account.Email;
            var user = await users.FindByIdAsync(account.Id);
            var passwordKey = $"DemoUsers:{account.Key}:Password";
            var password = configuration[passwordKey];
            var source = configuration is IConfigurationRoot root
                ? root.Providers.Reverse().FirstOrDefault(provider => provider.TryGet(passwordKey, out _))?.GetType().Name
                : null;
            var hasPassword = !string.IsNullOrWhiteSpace(password);
            var configured = hasPassword ? $"set via {source ?? "configuration"}" : "missing";
            if (user is null)
            {
                var otherUser = await users.FindByEmailAsync(email);
                Console.WriteLine($"{email}: seeded account missing; email in use by a different account: {otherUser is not null}; credential {configured}.");
                continue;
            }

            var roles = await users.GetRolesAsync(user);
            var team = user.TeamId is Guid teamId ? await database.Teams.FindAsync(teamId) : null;
            var passwordStatus = "not checked";
            if (!string.IsNullOrWhiteSpace(password))
            {
                var matches = user.PasswordHash is not null &&
                    users.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
                passwordStatus = matches ? "matches" : "does not match";
            }
            Console.WriteLine($"{email}: email matches: {IsDemoIdentity(user, account.Email)}; roles: {string.Join(", ", roles)}; team: {team?.Name ?? "none"}; locked out: {await users.IsLockedOutAsync(user)}; credential {configured}; password {passwordStatus}.");
        }

        var managerMatches = developmentTeam?.ManagerId == Guid.Parse(Accounts.Single(account => account.Key == "Manager").Id);
        Console.WriteLine($"Development team is managed by the demo Manager: {managerMatches}.");
    }

    public static async Task ResetPasswordsAsync(ApplicationDbContext database, UserManager<ApplicationUser> users,
        RefreshSessions sessions, IConfiguration configuration)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var account in Accounts)
        {
            var user = await users.FindByIdAsync(account.Id);
            if (user is null || !IsDemoIdentity(user, account.Email))
            {
                throw new InvalidOperationException($"Expected demo identity {account.Email} is missing. Check the database and seed the demo accounts first.");
            }

            await ResetPasswordAsync(users, sessions, user, GetConfiguredPassword(configuration, account.Key), account.Key);
        }

        await transaction.CommitAsync();
        Console.WriteLine($"Reset four demo passwords and revoked their refresh sessions in {database.Database.GetDbConnection().DataSource}.");
    }

    private static string GetConfiguredPassword(IConfiguration configuration, string accountKey)
    {
        var passwordKey = $"DemoUsers:{accountKey}:Password";
        var password = configuration[passwordKey];
        return !string.IsNullOrWhiteSpace(password)
            ? password
            : throw new InvalidOperationException($"Configure {passwordKey} before seeding or resetting demo accounts.");
    }

    private static async Task ResetPasswordAsync(UserManager<ApplicationUser> users, RefreshSessions sessions,
        ApplicationUser user, string password, string accountKey)
    {
        var resetToken = await users.GeneratePasswordResetTokenAsync(user);
        RequireSuccess(await users.ResetPasswordAsync(user, resetToken, password), accountKey);
        RequireSuccess(await users.ResetAccessFailedCountAsync(user), accountKey);
        if (await users.GetLockoutEnabledAsync(user))
        {
            RequireSuccess(await users.SetLockoutEndDateAsync(user, null), accountKey);
        }
        await sessions.RevokeAllAsync(user.Id, DateTime.UtcNow, CancellationToken.None);
    }

    private static bool IsDemoIdentity(ApplicationUser user, string email) =>
        string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);

    private static void RequireSuccess(IdentityResult result, string accountKey)
    {
        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Demo account {accountKey} could not be configured ({errorCodes}).");
        }
    }
}
