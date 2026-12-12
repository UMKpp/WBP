using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WBP.API.Authentication;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireCsrfHeaderAttribute : Attribute, IResourceFilter
{
    public const string HeaderName = "X-WBP-CSRF";

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        // A cross-origin browser can only send this header after a permitted CORS preflight.
        if (!string.Equals(context.HttpContext.Request.Headers[HeaderName], "1", StringComparison.Ordinal))
        {
            context.Result = new BadRequestObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = $"The {HeaderName} header is required."
            });
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
