using WBP.Application.Administration;

namespace WBP.Application.Notifications;

public sealed class NotificationQuery : PageQuery
{
    public bool? IsRead { get; init; }
}

public sealed record NotificationDetails(Guid Id, Guid? BookingId, string Message, bool IsRead, DateTime CreatedAtUtc);

public interface INotifications
{
    Task<PageResult<NotificationDetails>> ListAsync(Guid userId, NotificationQuery query, CancellationToken cancellationToken);
    Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);
}
