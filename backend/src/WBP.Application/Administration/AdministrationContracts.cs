using System.ComponentModel.DataAnnotations;

namespace WBP.Application.Administration;

public static class WbpRoles
{
    public const string Employee = "Employee";
    public const string Manager = "Manager";
    public const string Admin = "Admin";
    public const string AllowedRolePattern = Employee + "|" + Manager + "|" + Admin;

    public static bool WouldRemoveLastAdministrator(IEnumerable<string> currentRoles, string newRole, int administratorCount) =>
        newRole != Admin && administratorCount <= 1 && currentRoles.Contains(Admin);
}

public sealed class UserQuery : PageQuery
{
    public Guid? TeamId { get; init; }

    [RegularExpression(WbpRoles.AllowedRolePattern)]
    public string? Role { get; init; }
}

public sealed record UserDetails(Guid Id, string FullName, string? Email, Guid? TeamId, IReadOnlyList<string> Roles);
public sealed record TeamDetails(Guid Id, string Name)
{
    public Guid? ManagerId { get; init; }
    public string? ManagerFullName { get; init; }
}
public sealed record CreateTeamRequest([Required, StringLength(100)] string Name);
public sealed record SetTeamManagerRequest([property: System.Text.Json.Serialization.JsonRequired] Guid? ManagerId);
public sealed record SetUserRoleRequest([Required, RegularExpression(WbpRoles.AllowedRolePattern)] string Role);
public sealed record SetUserTeamRequest([property: System.Text.Json.Serialization.JsonRequired] Guid? TeamId);
public sealed record UpdateUserProfileRequest([Required, StringLength(100)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email);

public sealed record SaveBookingPolicyRequest(
    [Range(1, int.MaxValue)] int MaximumRoomBookingDurationInMinutes,
    [Range(1, int.MaxValue)] int MaximumDeskBookingDurationInMinutes,
    [Range(1, int.MaxValue)] int MaximumDaysAheadToBook,
    [Range(1, int.MaxValue)] int MaximumActiveBookings,
    [Required, Range(0, int.MaxValue)] int? ApprovalCapacityThreshold);

public sealed record BookingPolicyDetails(Guid Id, int MaximumRoomBookingDurationInMinutes,
    int MaximumDeskBookingDurationInMinutes, int MaximumDaysAheadToBook, int MaximumActiveBookings,
    int ApprovalCapacityThreshold, int MaximumWeeklyRecurrenceOccurrences);

public interface IAdministrationService
{
    Task<PageResult<UserDetails>> ListUsersAsync(UserQuery query, CancellationToken cancellationToken);
    Task<TeamDetails> CreateTeamAsync(CreateTeamRequest request, CancellationToken cancellationToken);
    Task DeleteTeamAsync(Guid teamId, CancellationToken cancellationToken);
    Task SetTeamManagerAsync(Guid teamId, SetTeamManagerRequest request, CancellationToken cancellationToken);
    Task<PageResult<TeamDetails>> ListTeamsAsync(PageQuery query, CancellationToken cancellationToken);
    Task SetUserRoleAsync(Guid userId, SetUserRoleRequest request, Guid actingAdminId,
        CancellationToken cancellationToken);
    Task SetUserTeamAsync(Guid userId, SetUserTeamRequest request, CancellationToken cancellationToken);
    Task UpdateUserProfileAsync(Guid userId, UpdateUserProfileRequest request);
    Task DeleteUserAsync(Guid userId, Guid actingAdminId, CancellationToken cancellationToken);
    Task<BookingPolicyDetails> GetPolicyAsync(CancellationToken cancellationToken);
    Task<BookingPolicyDetails> SavePolicyAsync(SaveBookingPolicyRequest request, CancellationToken cancellationToken);
}

public enum AdministrationError
{
    InvalidRequest,
    NotFound,
    Conflict,
    Forbidden
}

public sealed class AdministrationException(AdministrationError error, string message) : Exception(message)
{
    public AdministrationError Error { get; } = error;
}
