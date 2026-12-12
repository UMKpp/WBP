using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WBP.API.Authentication;
using WBP.Application.Administration;
using WBP.Application.Notifications;

namespace WBP.API.Bookings;

[ApiController]
[Route("api/v1/notifications")]
[Authorize(Policy = AuthConfiguration.EmployeeAccess)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(INotifications notifications) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.Identity!.Name!);

    [HttpGet]
    public Task<PageResult<NotificationDetails>> List([FromQuery] NotificationQuery query, CancellationToken cancellationToken) =>
        notifications.ListAsync(UserId, query, cancellationToken);

    [HttpPatch("{notificationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid notificationId, CancellationToken cancellationToken)
    {
        if (!await notifications.MarkReadAsync(UserId, notificationId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Notification not found.");
        }
        return NoContent();
    }
}
