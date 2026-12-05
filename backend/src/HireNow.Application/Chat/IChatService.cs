namespace HireNow.Application.Chat;

public sealed record ConversationSummary(Guid Id, string BuyerId, string SellerId, string ParticipantName,
                                         string? LastMessage, int UnreadCount);

public sealed record ChatMessagePage(IReadOnlyList<ChatMessage> Items, Guid? NextBefore);

public interface IChatService
{
    Task<Conversation> StartConversationAsync(string buyerId, string sellerId,
                                              CancellationToken cancellationToken = default);

    Task<Conversation?> GetConversationAsync(Guid conversationId, string userId,
                                             CancellationToken cancellationToken = default);

    Task<ChatMessage> SendMessageAsync(Guid conversationId, string senderId,
                                      string content, CancellationToken cancellationToken = default);

    Task<ChatMessagePage> GetMessagesAsync(Guid conversationId, string userId, Guid? before = null, int limit = 30,
                                           CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConversationSummary>> GetConversationsAsync(string userId,
                                                                   CancellationToken cancellationToken = default);

    Task MarkReadAsync(Guid conversationId, string userId, Guid throughMessageId, CancellationToken cancellationToken = default);
}
