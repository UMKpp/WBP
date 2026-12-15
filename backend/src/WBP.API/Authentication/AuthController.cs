using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.API.Authentication;

[ApiController]
[Route("api/v1/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(
    ApplicationDbContext database,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    SignInManager<ApplicationUser> signIn,
    JwtTokens jwtTokens,
    RefreshSessions refreshSessions) : ControllerBase
{
    private const string RefreshCookieName = "__Secure-WbpRefresh";

    [HttpPost("register")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var email = request.Email.Trim();
        if (await users.FindByEmailAsync(email) is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This email is already registered.");
        }

        var user = new ApplicationUser
        {
            FullName = request.FullName.Trim(), Email = email, UserName = email, TeamId = DatabaseSeed.DevelopmentTeamId
        };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return IdentityValidationProblem("registration", result);
        }

        if (!await roles.RoleExistsAsync(AuthConfiguration.Employee))
        {
            var roleResult = await roles.CreateAsync(new IdentityRole<Guid>(AuthConfiguration.Employee));
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException("The Employee role could not be created.");
            }
        }

        if (!(await users.AddToRoleAsync(user, AuthConfiguration.Employee)).Succeeded)
        {
            throw new InvalidOperationException("The Employee role could not be assigned.");
        }

        await transaction.CommitAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpPost("/api/v1/users")]
    [Authorize(Policy = AuthConfiguration.AdminAccess)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public Task<IActionResult> CreateUser(RegisterRequest request, CancellationToken cancellationToken) =>
        Register(request, cancellationToken);

    [HttpPost("login")]
    [RequireCsrfHeader]
    public async Task<ActionResult<AccessTokenResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !(await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true)).Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
        }

        var accessToken = jwtTokens.Create(user, await users.GetRolesAsync(user));
        var refresh = refreshSessions.Create(user.Id, DateTime.UtcNow);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        WriteRefreshCookie(refresh.CookieValue, refresh.Record.ExpiresAtUtc);
        return Ok(accessToken);
    }

    [HttpPost("refresh")]
    [RequireCsrfHeader]
    public async Task<ActionResult<AccessTokenResponse>> Refresh(CancellationToken cancellationToken)
    {
        // SQLite serializes these transactions before the token is read.
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var currentToken = await refreshSessions.FindAsync(Request.Cookies[RefreshCookieName], cancellationToken);
        var nowUtc = DateTime.UtcNow;
        if (currentToken is null || currentToken.ExpiresAtUtc <= nowUtc)
        {
            return InvalidRefreshSession();
        }

        if (currentToken.RevokedAtUtc is not null)
        {
            if (currentToken.ReplacedByTokenId is not null)
            {
                await refreshSessions.RevokeAllAsync(currentToken.UserId, nowUtc, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return InvalidRefreshSession();
        }

        var user = await users.FindByIdAsync(currentToken.UserId.ToString());
        if (user is null || await users.IsLockedOutAsync(user))
        {
            return InvalidRefreshSession();
        }

        var accessToken = jwtTokens.Create(user, await users.GetRolesAsync(user));
        var replacement = refreshSessions.Create(user.Id, nowUtc);
        currentToken.RevokedAtUtc = nowUtc;
        currentToken.ReplacedByToken = replacement.Record;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        WriteRefreshCookie(replacement.CookieValue, replacement.Record.ExpiresAtUtc);
        return Ok(accessToken);
    }

    [HttpPost("logout")]
    [RequireCsrfHeader]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var currentToken = await refreshSessions.FindAsync(Request.Cookies[RefreshCookieName], cancellationToken);
        var nowUtc = DateTime.UtcNow;
        if (currentToken is not null && currentToken.ExpiresAtUtc > nowUtc)
        {
            if (currentToken.ReplacedByTokenId is not null)
            {
                await refreshSessions.RevokeAllAsync(currentToken.UserId, nowUtc, cancellationToken);
            }
            else if (currentToken.RevokedAtUtc is null)
            {
                currentToken.RevokedAtUtc = nowUtc;
                await database.SaveChangesAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions());
        return NoContent();
    }

    [HttpPost("change-password")]
    [Authorize(Policy = AuthConfiguration.EmployeeAccess)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await users.GetUserAsync(User);
        if (user?.SecurityStamp is null ||
            JwtTokens.HashSecurityStamp(user.SecurityStamp) != User.FindFirst(JwtTokens.SecurityStampClaim)?.Value)
        {
            return Unauthorized();
        }

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return IdentityValidationProblem("password", result);
        }

        await refreshSessions.RevokeAllAsync(user.Id, DateTime.UtcNow, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions());
        return NoContent();
    }

    private ActionResult InvalidRefreshSession()
    {
        Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions());
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid or expired refresh session.");
    }

    private void WriteRefreshCookie(string cookieValue, DateTime expiresAtUtc)
    {
        var options = RefreshCookieOptions();
        options.Expires = expiresAtUtc;
        Response.Cookies.Append(RefreshCookieName, cookieValue, options);
    }

    private static CookieOptions RefreshCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth",
        IsEssential = true
    };

    private ActionResult IdentityValidationProblem(string field, IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(field, error.Description);
        }

        return ValidationProblem(ModelState);
    }
}
