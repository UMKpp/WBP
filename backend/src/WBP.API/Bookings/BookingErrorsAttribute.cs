using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using WBP.Application.Bookings;

namespace WBP.API.Bookings;

[AttributeUsage(AttributeTargets.Class)]
public sealed class BookingErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not BookingException exception)
        {
            return;
        }

        var statusCode = exception.Error switch
        {
            BookingError.InvalidRequest => StatusCodes.Status400BadRequest,
            BookingError.NotFound => StatusCodes.Status404NotFound,
            BookingError.Conflict => StatusCodes.Status409Conflict,
            _ => throw new InvalidOperationException("Unsupported booking error.")
        };

        var problemFactory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = problemFactory.CreateProblemDetails(context.HttpContext, statusCode, title: exception.Message);
        context.Result = new ObjectResult(problem) { StatusCode = statusCode, ContentTypes = { "application/problem+json" } };
        context.ExceptionHandled = true;
    }
}
