using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using WBP.API.Authentication;
using WBP.Infrastructure.Identity;

namespace WBP.UnitTests;

[TestClass]
public class JwtTokensTests
{
    [TestMethod]
    public void TokenIsSignedForTheConfiguredIssuerAndAudience()
    {
        var settings = new JwtSettings
        {
            Issuer = "WBP.TestIssuer",
            Audience = "WBP.TestAudience",
            SigningKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
        };
        var configuredSettings = new Mock<IOptions<JwtSettings>>();
        configuredSettings.SetupGet(options => options.Value).Returns(settings);
        var tokens = new JwtTokens(configuredSettings.Object);
        var user = new ApplicationUser { Id = Guid.NewGuid(), FullName = "Test Manager", SecurityStamp = Guid.NewGuid().ToString() };

        var response = tokens.Create(user, ["Manager"]);
        var principal = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(response.AccessToken,
            new TokenValidationParameters
            {
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
                ValidateIssuerSigningKey = true,
                ValidIssuer = settings.Issuer,
                ValidAudience = settings.Audience,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = "role"
            }, out _);

        Assert.AreEqual(user.Id.ToString(), principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.AreEqual(user.FullName, principal.FindFirst(JwtRegisteredClaimNames.Name)?.Value);
        Assert.IsTrue(principal.IsInRole("Manager"));
        Assert.IsFalse(principal.Claims.Any(claim => claim.Value == user.SecurityStamp));
    }
}
