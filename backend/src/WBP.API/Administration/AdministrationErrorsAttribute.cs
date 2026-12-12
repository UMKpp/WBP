using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WBP.Application.Administration;

namespace WBP.API.Administration;

[AttributeUsage(AttributeTargets.Class)]
public sealed class AdministrationErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not AdministrationException exception)
        {
            return;
        }

        var statusCode = exception.Error switch
        {
            AdministrationError.InvalidRequest => StatusCodes.Status400BadRequest,
            AdministrationError.NotFound => StatusCodes.Status404NotFound,
            AdministrationError.Conflict => StatusCodes.Status409Conflict,
            AdministrationError.Forbidden => StatusCodes.Status403Forbidden,
            _ => throw new InvalidOperationException("Unsupported administration error.")
        };
        var problemFactory = context.HttpContext.RequestServices
            .GetRequiredService<Microsoft.AspNetCore.Mvc.Infrastructure.ProblemDetailsFactory>();
        var problem = problemFactory.CreateProblemDetails(context.HttpContext, statusCode, title: exception.Message);
        context.Result = new ObjectResult(problem) { StatusCode = statusCode, ContentTypes = { "application/problem+json" } };
        context.ExceptionHandled = true;
    }
}
