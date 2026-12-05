using HireNow.Api.Endpoints;
using HireNow.Application.Notifications;
using HireNow.Domain;
using Microsoft.AspNetCore.SignalR;

namespace HireNow.Api.Hubs;

internal sealed class NotificationDelivery(IHubContext<ChatHub> hub, ILogger<NotificationDelivery> logger) : INotificationDelivery
{
    public Task PublishAsync(Notification notification) =>
        SendAsync(notification.RecipientUserId, "ReceiveNotification", NotificationResponse.From(notification));

    public Task ReadChangedAsync(string userId) => SendAsync(userId, "NotificationsRead", null);

    public Task MessagesReadAsync(Guid conversationId, IReadOnlyList<ChatMessage> messages) =>
        messages.Count == 0 ? Task.CompletedTask : SendAsync(messages[0].SenderId, "MessagesRead", new
        {
            conversationId,
            messageIds = messages.Select(message => message.Id).ToArray(),
            readAt = DateTime.SpecifyKind(messages[0].ReadAt!.Value, DateTimeKind.Utc),
        });

    private async Task SendAsync(string userId, string eventName, object? payload)
    {
        try
        {
            await hub.Clients.User(userId).SendAsync(eventName, payload);
        }
        catch (Exception exception)
        {
            // Persistence already succeeded. Reconnecting clients refresh from the database.
            logger.LogWarning(exception, "Could not deliver {EventName} to {UserId}", eventName, userId);
        }
    }
}
