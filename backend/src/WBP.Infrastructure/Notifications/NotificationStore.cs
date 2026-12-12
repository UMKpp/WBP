using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;
using WBP.Application.Notifications;
using WBP.Infrastructure.Administration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Notifications;

public sealed class NotificationStore(ApplicationDbContext database) : INotifications
{
    public Task<PageResult<NotificationDetails>> ListAsync(Guid userId, NotificationQuery query,
        CancellationToken cancellationToken)
    {
        var notifications = database.Notifications.AsNoTracking().Where(notification => notification.UserId == userId);
        if (query.IsRead is bool isRead)
        {
            notifications = notifications.Where(notification => notification.IsRead == isRead);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            notifications = notifications.Where(notification => notification.Message.Contains(search));
        }

        return DatabasePage.ReadAsync(notifications.OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenBy(notification => notification.Id)
            .Select(notification => new NotificationDetails(notification.Id, notification.BookingId, notification.Message,
                notification.IsRead, notification.CreatedAtUtc)), query, cancellationToken);
    }

    public async Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken) =>
        await database.Notifications.Where(notification => notification.Id == notificationId && notification.UserId == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(notification => notification.IsRead, true), cancellationToken) > 0;
}
