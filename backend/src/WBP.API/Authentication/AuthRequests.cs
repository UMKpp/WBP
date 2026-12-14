using System.ComponentModel.DataAnnotations;

namespace WBP.API.Authentication;

public sealed record RegisterRequest(
    [Required, StringLength(100)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 9)] string Password);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record ChangePasswordRequest(
    [Required, StringLength(128)] string CurrentPassword,
    [Required, StringLength(128, MinimumLength = 9)] string NewPassword);

public sealed record AccessTokenResponse(string AccessToken, int ExpiresInSeconds);
