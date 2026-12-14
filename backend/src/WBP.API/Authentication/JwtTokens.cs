using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WBP.Infrastructure.Identity;

namespace WBP.API.Authentication;

public sealed class JwtSettings
{
    [Required]
    public string Issuer { get; init; } = "";

    [Required]
    public string Audience { get; init; } = "";

    [Required]
    public string SigningKey { get; init; } = "";

    internal SymmetricSecurityKey GetSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}

public sealed class JwtTokens(IOptions<JwtSettings> settings)
{
    internal const string SecurityStampClaim = "security_stamp_hash";
    private const int AccessTokenLifetimeInSeconds = 15 * 60;

    internal static string HashSecurityStamp(string securityStamp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp)));

    public AccessTokenResponse Create(ApplicationUser user, IEnumerable<string> roles)
    {
        var jwt = settings.Value;
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(SecurityStampClaim, HashSecurityStamp(user.SecurityStamp!))
        };
        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var token = new JwtSecurityToken(jwt.Issuer, jwt.Audience, claims,
            notBefore: now, expires: now.AddSeconds(AccessTokenLifetimeInSeconds),
            signingCredentials: new SigningCredentials(jwt.GetSigningKey(), SecurityAlgorithms.HmacSha256));

        return new AccessTokenResponse(new JwtSecurityTokenHandler().WriteToken(token), AccessTokenLifetimeInSeconds);
    }
}
