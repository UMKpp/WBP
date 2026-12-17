using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using WBP.Application.Administration;
using WBP.Infrastructure.Identity;
using WBP.Infrastructure.Persistence;

namespace WBP.API.Authentication;

internal static class AuthConfiguration
{
    internal const string Employee = WbpRoles.Employee;
    internal const string Manager = WbpRoles.Manager;
    internal const string Admin = WbpRoles.Admin;
    internal const string EmployeeAccess = "EmployeeAccess";
    internal const string ManagerAccess = "ManagerAccess";
    internal const string AdminAccess = "AdminAccess";

    internal static void AddWbpAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 9;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireDigit = true;
            options.Password.RequireNonAlphanumeric = true;
            options.ClaimsIdentity.UserIdClaimType = JwtRegisteredClaimNames.Sub;
        })
            .AddRoles<IdentityRole<Guid>>()
            .AddPasswordValidator<MaximumPasswordLengthValidator>()
            .AddSignInManager()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddOptions<JwtSettings>().BindConfiguration("Jwt").ValidateDataAnnotations()
            .Validate(settings => Encoding.UTF8.GetByteCount(settings.SigningKey) >= 32,
                "Jwt:SigningKey must contain at least 32 bytes.").ValidateOnStart();
        services.AddSingleton<JwtTokens>();
        services.AddScoped<RefreshSessions>();
        services.AddAuthentication().AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, settings) =>
            {
                var jwt = settings.Value;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.GetSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = "role"
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var subject = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                        if (!Guid.TryParse(subject, out var userId))
                        {
                            context.Fail("The access token has no valid subject.");
                            return;
                        }

                        var database = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                        var requestAborted = context.HttpContext.RequestAborted;
                        string? securityStamp;
                        try
                        {
                            securityStamp = await database.Users.Where(user => user.Id == userId)
                                .Select(user => user.SecurityStamp).SingleOrDefaultAsync(requestAborted);
                        }
                        catch (OperationCanceledException) when (requestAborted.IsCancellationRequested)
                        {
                            context.Fail("The request was cancelled before the security stamp could be checked.");
                            return;
                        }
                        var tokenStampHash = context.Principal?.FindFirstValue(JwtTokens.SecurityStampClaim);
                        if (securityStamp is null || JwtTokens.HashSecurityStamp(securityStamp) != tokenStampHash)
                        {
                            context.Fail("The access token is no longer valid.");
                        }
                    }
                };
            });
        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(
                JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build())
            .AddPolicy(EmployeeAccess, policy => policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().RequireRole(Employee, Manager, Admin))
            .AddPolicy(ManagerAccess, policy => policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().RequireRole(Manager, Admin))
            .AddPolicy(AdminAccess, policy => policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().RequireRole(Admin));

        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (allowedOrigins.Any(origin => origin.Contains('*')))
        {
            throw new InvalidOperationException("CORS requires explicit allowed origins.");
        }

        services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins(allowedOrigins).AllowCredentials()
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE").WithHeaders("Content-Type", "Authorization", RequireCsrfHeaderAttribute.HeaderName)));
    }

    internal static void AddWbpSwagger(this IServiceCollection services)
    {
        services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });
            options.OperationFilter<AuthOperationFilter>();
        });
    }
}

public sealed class AuthOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.IsDefined(typeof(RequireCsrfHeaderAttribute), inherit: true))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = RequireCsrfHeaderAttribute.HeaderName,
                In = ParameterLocation.Header,
                Required = true,
                Description = "Send the value 1.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }

        if (context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }
    }
}
