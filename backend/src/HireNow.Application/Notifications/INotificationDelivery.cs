using HireNow.Domain;

namespace HireNow.Application.Notifications;

public interface INotificationDelivery
{
    Task PublishAsync(Notification notification);
    Task ReadChangedAsync(string userId);
    Task MessagesReadAsync(Guid conversationId, IReadOnlyList<ChatMessage> messages);
}
