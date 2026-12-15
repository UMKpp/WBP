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
    public async Task<PageResult<UserDetails>> ListUsersAsync(UserQuery query, CancellationToken cancellationToken)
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

        var userPage = await DatabasePage.ReadAsync(matchingUsers.OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Select(user => new { user.Id, user.FullName, user.Email, user.TeamId }), query, cancellationToken);
        var userIds = userPage.Items.Select(user => user.Id).ToArray();
        var roleAssignments = await (from assignment in database.UserRoles
            join role in database.Roles on assignment.RoleId equals role.Id
            where userIds.Contains(assignment.UserId)
            orderby role.Name
            select new { assignment.UserId, RoleName = role.Name! }).ToListAsync(cancellationToken);
        var rolesByUser = roleAssignments.ToLookup(assignment => assignment.UserId, assignment => assignment.RoleName);
        var details = userPage.Items.Select(user => new UserDetails(user.Id, user.FullName, user.Email, user.TeamId,
            rolesByUser[user.Id].ToList())).ToList();

        return new PageResult<UserDetails>(details, userPage.Page, userPage.PageSize, userPage.TotalCount);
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
            .Select(team => new TeamDetails(team.Id, team.Name)
            {
                ManagerId = team.ManagerId,
                ManagerFullName = database.Users.Where(user => user.Id == team.ManagerId)
                    .Select(user => user.FullName).FirstOrDefault()
            }), query, cancellationToken);
    }

    public async Task<TeamDetails> CreateTeamAsync(CreateTeamRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var normalizedName = name.ToUpperInvariant();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await database.Teams.AnyAsync(team => team.Name.ToUpper() == normalizedName, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "A team with this name already exists.");
        }

        var team = new Team { Id = Guid.NewGuid(), Name = name };
        database.Teams.Add(team);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new TeamDetails(team.Id, team.Name);
    }

    public async Task DeleteTeamAsync(Guid teamId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var team = await database.Teams.FindAsync([teamId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Team not found.");

        if (teamId == DatabaseSeed.DevelopmentTeamId)
        {
            throw new AdministrationException(AdministrationError.Conflict, "The default team is required for employee registration.");
        }

        if (team.ManagerId.HasValue || await database.Users.AnyAsync(user => user.TeamId == teamId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict,
                "Unassign the manager and remove all users from this team before deleting it.");
        }

        database.Teams.Remove(team);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetTeamManagerAsync(Guid teamId, SetTeamManagerRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var team = await database.Teams.FindAsync([teamId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Team not found.");

        if (request.ManagerId is Guid managerId)
        {
            var manager = await users.FindByIdAsync(managerId.ToString());
            if (manager is null || !await users.IsInRoleAsync(manager, WbpRoles.Manager))
            {
                throw new AdministrationException(AdministrationError.InvalidRequest,
                    "Select a user with the Manager role.");
            }

            if ((manager.TeamId.HasValue && manager.TeamId != teamId) ||
                await database.Teams.AnyAsync(other => other.Id != teamId && other.ManagerId == managerId, cancellationToken))
            {
                throw new AdministrationException(AdministrationError.Conflict, "This manager is assigned to another team.");
            }

            if (manager.TeamId is null)
            {
                manager.TeamId = teamId;
                RequireIdentitySuccess(await users.UpdateAsync(manager));
            }
        }

        team.ManagerId = request.ManagerId;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
        var needsDefaultTeam = (request.Role is WbpRoles.Employee or WbpRoles.Manager) &&
            user.TeamId != DatabaseSeed.DevelopmentTeamId;
        if (currentRoles.Count == 1 && currentRoles[0] == request.Role && !needsDefaultTeam)
        {
            return;
        }

        var normalizedAdminRole = roles.NormalizeKey(WbpRoles.Admin);
        var administratorCount = await database.UserRoles.CountAsync(assignment =>
            database.Roles.Any(role => role.Id == assignment.RoleId && role.NormalizedName == normalizedAdminRole),
            cancellationToken);
        if (WbpRoles.WouldRemoveLastAdministrator(currentRoles, request.Role, administratorCount))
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

        if (needsDefaultTeam)
        {
            user.TeamId = DatabaseSeed.DevelopmentTeamId;
        }

        if (request.Role != WbpRoles.Manager || needsDefaultTeam)
        {
            await database.Teams.Where(team => team.ManagerId == userId &&
                (request.Role != WbpRoles.Manager || team.Id != DatabaseSeed.DevelopmentTeamId))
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

    public async Task UpdateUserProfileAsync(Guid userId, UpdateUserProfileRequest request)
    {
        var user = await FindUserAsync(userId);
        var email = request.Email.Trim();
        var existingUser = await users.FindByEmailAsync(email);
        if (existingUser is not null && existingUser.Id != userId)
        {
            throw new AdministrationException(AdministrationError.Conflict, "This email address is already in use.");
        }

        user.FullName = request.FullName.Trim();
        if (user.Email != email)
        {
            if (users.NormalizeEmail(user.Email) != users.NormalizeEmail(email)) user.EmailConfirmed = false;
            user.Email = email;
            user.UserName = email;
        }

        RequireIdentitySuccess(await users.UpdateAsync(user));
    }

    public async Task DeleteUserAsync(Guid userId, Guid actingAdminId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var actingAdmin = await FindUserAsync(actingAdminId);
        if (!await users.IsInRoleAsync(actingAdmin, WbpRoles.Admin))
        {
            throw new AdministrationException(AdministrationError.Forbidden, "Administrator access is required.");
        }
        if (userId == actingAdminId)
        {
            throw new AdministrationException(AdministrationError.Conflict, "You cannot delete your own administrator account.");
        }

        var user = await FindUserAsync(userId);
        // The acting administrator is verified above and cannot delete their own account.
        if (await database.Teams.AnyAsync(team => team.ManagerId == userId, cancellationToken) ||
            await database.Bookings.AnyAsync(booking => booking.UserId == userId, cancellationToken) ||
            await database.BookingRecurrences.AnyAsync(recurrence => recurrence.UserId == userId, cancellationToken) ||
            await database.BookingAuditLogs.AnyAsync(log => log.ChangedByUserId == userId, cancellationToken) ||
            await database.Notifications.AnyAsync(notification => notification.UserId == userId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict,
                "This user cannot be deleted while linked to a managed team, bookings, audit history or notifications.");
        }

        RequireIdentitySuccess(await users.DeleteAsync(user));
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
