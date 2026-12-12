using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Administration;

public sealed class AdministrationService(ApplicationDbContext database, UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles, RefreshSessions refreshSessions) : IAdministrationService
{
    public Task<PageResult<UserDetails>> ListUsersAsync(UserQuery query, CancellationToken cancellationToken)
    {
        var matchingUsers = database.Users.AsNoTracking();
        if (query.TeamId is Guid teamId)
        {
            matchingUsers = matchingUsers.Where(user => user.TeamId == teamId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            matchingUsers = matchingUsers.Where(user => user.FullName.ToUpper().Contains(search) ||
                (user.NormalizedEmail != null && user.NormalizedEmail.Contains(search)));
        }

        if (!string.IsNullOrEmpty(query.Role))
        {
            matchingUsers = matchingUsers.Where(user => database.UserRoles.Any(link => link.UserId == user.Id &&
                database.Roles.Any(role => role.Id == link.RoleId && role.Name == query.Role)));
        }

        return DatabasePage.ReadAsync(matchingUsers.OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Select(user => new UserDetails(user.Id, user.FullName, user.Email, user.TeamId,
                database.Roles.Where(role => database.UserRoles.Any(link => link.UserId == user.Id && link.RoleId == role.Id))
                    .OrderBy(role => role.Name).ThenBy(role => role.Id).Select(role => role.Name!).ToList())),
            query, cancellationToken);
    }

    public Task<PageResult<TeamDetails>> ListTeamsAsync(PageQuery query, CancellationToken cancellationToken)
    {
        var teams = database.Teams.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            teams = teams.Where(team => team.Name.ToUpper().Contains(search));
        }

        return DatabasePage.ReadAsync(teams.OrderBy(team => team.Name).ThenBy(team => team.Id)
            .Select(team => new TeamDetails(team.Id, team.Name)), query, cancellationToken);
    }

    public async Task SetUserRoleAsync(Guid userId, SetUserRoleRequest request, Guid actingAdminId,
        CancellationToken cancellationToken)
    {
        // SQLite takes the write lock before reading the current administrators.
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var actingAdmin = await users.FindByIdAsync(actingAdminId.ToString());
        if (actingAdmin is null || !await users.IsInRoleAsync(actingAdmin, WbpRoles.Admin))
        {
            throw new AdministrationException(AdministrationError.Forbidden, "Administrator access is required.");
        }

        var user = await FindUserAsync(userId);
        var currentRoles = await users.GetRolesAsync(user);
        if (currentRoles.Count == 1 && currentRoles[0] == request.Role)
        {
            return;
        }

        if (request.Role != WbpRoles.Admin && currentRoles.Contains(WbpRoles.Admin) &&
            (await users.GetUsersInRoleAsync(WbpRoles.Admin)).Count == 1)
        {
            throw new AdministrationException(AdministrationError.Conflict, "The last administrator cannot be removed.");
        }

        if (!await roles.RoleExistsAsync(request.Role))
        {
            RequireIdentitySuccess(await roles.CreateAsync(new IdentityRole<Guid>(request.Role)));
        }

        if (!currentRoles.Contains(request.Role))
        {
            RequireIdentitySuccess(await users.AddToRoleAsync(user, request.Role));
        }

        var rolesToRemove = currentRoles.Where(role => role != request.Role).ToList();
        if (rolesToRemove.Count > 0)
        {
            RequireIdentitySuccess(await users.RemoveFromRolesAsync(user, rolesToRemove));
        }

        if (request.Role != WbpRoles.Manager)
        {
            await database.Teams.Where(team => team.ManagerId == userId)
                .ExecuteUpdateAsync(update => update.SetProperty(team => team.ManagerId, (Guid?)null), cancellationToken);
        }

        RequireIdentitySuccess(await users.UpdateSecurityStampAsync(user));
        await refreshSessions.RevokeAllAsync(userId, DateTime.UtcNow, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetUserTeamAsync(Guid userId, SetUserTeamRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await FindUserAsync(userId);
        if (request.TeamId is Guid teamId && !await database.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.InvalidRequest, "The selected team does not exist.");
        }

        if (user.TeamId != request.TeamId)
        {
            user.TeamId = request.TeamId;
            RequireIdentitySuccess(await users.UpdateAsync(user));
            await database.Teams.Where(team => team.ManagerId == userId && team.Id != request.TeamId)
                .ExecuteUpdateAsync(update => update.SetProperty(team => team.ManagerId, (Guid?)null), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<BookingPolicyDetails> GetPolicyAsync(CancellationToken cancellationToken) =>
        ToPolicyDetails(await FindPolicyAsync(cancellationToken));

    public async Task<BookingPolicyDetails> SavePolicyAsync(SaveBookingPolicyRequest request, CancellationToken cancellationToken)
    {
        var policy = await FindPolicyAsync(cancellationToken);
        policy.MaximumRoomBookingDurationInMinutes = request.MaximumRoomBookingDurationInMinutes;
        policy.MaximumDeskBookingDurationInMinutes = request.MaximumDeskBookingDurationInMinutes;
        policy.MaximumDaysAheadToBook = request.MaximumDaysAheadToBook;
        policy.MaximumActiveBookings = request.MaximumActiveBookings;
        policy.ApprovalCapacityThreshold = request.ApprovalCapacityThreshold!.Value;
        await database.SaveChangesAsync(cancellationToken);
        return ToPolicyDetails(policy);
    }

    private async Task<ApplicationUser> FindUserAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString())
        ?? throw new AdministrationException(AdministrationError.NotFound, "User not found.");

    private async Task<Policy> FindPolicyAsync(CancellationToken cancellationToken) =>
        await database.Policies.SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationError.NotFound, "Booking policy not found.");

    private static BookingPolicyDetails ToPolicyDetails(Policy policy) =>
        new(policy.Id, policy.MaximumRoomBookingDurationInMinutes, policy.MaximumDeskBookingDurationInMinutes,
            policy.MaximumDaysAheadToBook, policy.MaximumActiveBookings, policy.ApprovalCapacityThreshold,
            policy.MaximumWeeklyRecurrenceOccurrences);

    private static void RequireIdentitySuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new AdministrationException(AdministrationError.Conflict, "The user or role could not be updated. Reload and try again.");
        }
    }
}
