using HireNow.Application.Notifications;

namespace HireNow.Application.Chat;

public sealed class ChatService(IChatData data, NotificationService notifications, INotificationDelivery delivery,
                                IChatActivity activity) : IChatService
{
    public async Task<Conversation> StartConversationAsync(string buyerId, string sellerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(buyerId);

        if (string.IsNullOrWhiteSpace(sellerId) || buyerId == sellerId)
        {
            throw new ArgumentException("Choose another user's profile to start a conversation.");
        }

        var conversation = await data.FindExistingAsync(buyerId, sellerId, cancellationToken);

        if (conversation is not null)
        {
            return conversation;
        }

        var hasProfile = await data.HasProfileAsync(sellerId, cancellationToken);
        var hasPublishedService = !hasProfile && await data.HasPublishedServiceAsync(sellerId, cancellationToken);

        if (!hasProfile && !hasPublishedService)
        {
            throw new ArgumentException("The recipient's profile or published service does not exist.");
        }

        conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            BuyerId = buyerId,
            SellerId = sellerId,
            CreatedAt = DateTime.UtcNow,
        };

        data.Add(conversation);
        await data.SaveChangesAsync(cancellationToken);

        return conversation;
    }

    public async Task<Conversation?> GetConversationAsync(Guid conversationId, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return await data.FindParticipantConversationAsync(conversationId, userId, cancellationToken);
    }

    public Task<IReadOnlyList<ConversationSummary>> GetConversationsAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return data.GetParticipantConversationsAsync(userId, cancellationToken);
    }

    public async Task<ChatMessagePage> GetMessagesAsync(Guid conversationId, string userId,
                                                        Guid? before = null, int limit = 30,
                                                        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (!await data.IsParticipantAsync(conversationId, userId, cancellationToken))
        {
            throw new KeyNotFoundException("Conversation not found.");
        }

        return await data.GetMessagesAsync(conversationId, before, Math.Clamp(limit, 1, 100), cancellationToken);
    }

    public async Task<ChatMessage> SendMessageAsync(Guid conversationId, string senderId,
                                                    string content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(senderId);

        content = content?.Trim() ?? string.Empty;

        if (content.Length == 0 || content.Length > 2000)
        {
            throw new ArgumentException("Messages must contain between 1 and 2000 characters.");
        }

        var conversation = await data.FindParticipantConversationAsync(conversationId, senderId, cancellationToken);
        if (conversation is null)
        {
            throw new KeyNotFoundException("Conversation not found.");
        }

        var message = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            SenderId = senderId,
            Content = content,
            SentAt = DateTime.UtcNow,
        };

        data.Add(message);
        var recipientId = senderId == conversation.BuyerId ? conversation.SellerId : conversation.BuyerId;
        var notification = activity.IsActive(recipientId, conversationId) ? null : notifications.AddForMessage(message, recipientId);

        await data.SaveChangesAsync(cancellationToken);

        if (notification is not null)
        {
            await notifications.PublishAsync(notification);
        }

        return message;
    }

    public async Task MarkReadAsync(Guid conversationId, string userId, Guid throughMessageId, CancellationToken cancellationToken = default)
    {
        if (!await data.IsParticipantAsync(conversationId, userId, cancellationToken))
        {
            throw new KeyNotFoundException("Conversation not found.");
        }

        var messages = await data.MarkReadAsync(conversationId, userId, throughMessageId, cancellationToken);
        await delivery.ReadChangedAsync(userId);
        await delivery.MessagesReadAsync(conversationId, messages);
    }
}
