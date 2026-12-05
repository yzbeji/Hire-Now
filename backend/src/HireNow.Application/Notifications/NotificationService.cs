using HireNow.Domain;

namespace HireNow.Application.Notifications;

public sealed class NotificationService(INotificationData data, INotificationDelivery delivery)
{
    // Queue alongside the business change; its existing SaveChanges commits both atomically.
    public Notification AddForOrder(Order order, string recipientUserId, string type, string title)
    {
        var notification = new Notification
        {
            RecipientUserId = recipientUserId,
            Type = type,
            Title = title,
            Body = order.Listing?.Title ?? "Service request",
            Order = order,
        };
        data.Add(notification);
        return notification;
    }

    public Notification AddForMessage(ChatMessage message, string recipientUserId)
    {
        var notification = new Notification
        {
            RecipientUserId = recipientUserId,
            Type = "NewMessage",
            Title = "New message",
            Body = message.Content.Length > 120 ? message.Content[..120] + "…" : message.Content,
            ConversationId = message.ConversationId,
            Message = message,
        };
        data.Add(notification);
        return notification;
    }

    public Task PublishAsync(Notification notification) => delivery.PublishAsync(notification);

    public Task<IReadOnlyList<Notification>> GetAsync(string userId, int limit, long? before, CancellationToken cancellationToken) =>
        data.GetAsync(userId, Math.Clamp(limit, 1, 100), before, cancellationToken);

    public Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken) =>
        data.CountUnreadAsync(userId, cancellationToken);

    public async Task<bool> MarkReadAsync(long id, string userId, CancellationToken cancellationToken)
    {
        var notification = await data.FindAsync(id, userId, cancellationToken);
        if (notification is null)
        {
            return false;
        }

        notification.ReadAt ??= DateTime.UtcNow;
        await data.SaveChangesAsync(cancellationToken);
        await delivery.ReadChangedAsync(userId);
        return true;
    }

    public async Task MarkAllReadAsync(string userId, long throughId, CancellationToken cancellationToken)
    {
        var notifications = await data.GetUnreadAsync(userId, throughId, cancellationToken);
        var now = DateTime.UtcNow;

        foreach (var notification in notifications)
        {
            notification.ReadAt = now;
        }

        await data.SaveChangesAsync(cancellationToken);
        await delivery.ReadChangedAsync(userId);
    }
}
