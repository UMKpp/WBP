using Microsoft.AspNetCore.Identity;

namespace WBP.Infrastructure.Identity;

public sealed class MaximumPasswordLengthValidator : IPasswordValidator<ApplicationUser>
{
    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        const int maximumLength = 128;
        var result = password?.Length > maximumLength
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordTooLong",
                Description = $"Passwords must contain at most {maximumLength} characters."
            })
            : IdentityResult.Success;
        return Task.FromResult(result);
    }
}
