using HireNow.Application.Chat;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class ChatData(HireNowDbContext db) : IChatData
{
    public Task<Conversation?> FindExistingAsync(string buyerId, string sellerId, CancellationToken cancellationToken)
    {
        return db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.BuyerId == buyerId &&
                                                                        c.SellerId == sellerId, cancellationToken);
    }

    public Task<bool> HasProfileAsync(string userId, CancellationToken cancellationToken)
    {
        return db.Profiles.AnyAsync(p => p.UserId == userId, cancellationToken);
    }

    public Task<bool> HasPublishedServiceAsync(string userId, CancellationToken cancellationToken)
    {
        return db.Listings.AnyAsync(l => l.UserId == userId && l.Status == ListingStatus.Published, cancellationToken);
    }

    public Task<Conversation?> FindParticipantConversationAsync(Guid id, string userId, CancellationToken cancellationToken)
    {
        return ParticipantConversations(userId).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ConversationSummary>> GetParticipantConversationsAsync(string userId, CancellationToken cancellationToken)
    {
        return await ParticipantConversations(userId)
            .OrderByDescending(c => c.Messages.Select(m => (DateTime?)m.SentAt).Max() ?? c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new ConversationSummary(c.Id, c.BuyerId, c.SellerId,
                db.Profiles.Where(p => p.UserId == (c.BuyerId == userId ? c.SellerId : c.BuyerId))
                    .Select(p => p.DisplayName).FirstOrDefault() ?? (c.BuyerId == userId ? "Service provider" : "Service seeker"),
                c.Messages.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id.ToString())
                    .Select(m => m.Content).FirstOrDefault(),
                c.Messages.Count(m => m.SenderId != userId && m.ReadAt == null)))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsParticipantAsync(Guid id, string userId, CancellationToken cancellationToken)
    {
        return ParticipantConversations(userId).AnyAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<ChatMessagePage> GetMessagesAsync(Guid id, Guid? before, int limit, CancellationToken cancellationToken)
    {
        var query = db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == id);
        if (before.HasValue)
        {
            var anchor = await query.SingleOrDefaultAsync(m => m.Id == before.Value, cancellationToken)
                ?? throw new KeyNotFoundException("Message not found.");

            var anchorId = anchor.Id.ToString();

            // For equal timestamps, a smaller ID string comes before the anchor

            // SQL Server's uniqueidentifier ordering does not compare GUIDs by their bit patterns
            // Convert GUIDs to strings to ensure consistent tie-breaking with the browser's string ordering
            // https://learn.microsoft.com/en-us/sql/t-sql/data-types/uniqueidentifier-transact-sql

            query = query.Where(m => m.SentAt < anchor.SentAt || 
                    (m.SentAt == anchor.SentAt && string.Compare(m.Id.ToString(), anchorId) < 0));
        }

        var messages = await query.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id.ToString())
                                                                   .Take(limit + 1).ToListAsync(cancellationToken);

        var hasMore = messages.Count > limit;
        var items = messages.Take(limit).Reverse().ToList();
        return new ChatMessagePage(items, NextBefore: hasMore ? items[0].Id : null);
    }

    public async Task<IReadOnlyList<ChatMessage>> MarkReadAsync(Guid conversationId, string userId, Guid throughMessageId, CancellationToken cancellationToken)
    {
        var lastReadMessage = await db.ChatMessages.AsNoTracking()
            .SingleOrDefaultAsync(
                message => message.ConversationId == conversationId && message.Id == throughMessageId,
                cancellationToken)
            ?? throw new KeyNotFoundException("Message not found.");

        var readThroughTime = lastReadMessage.SentAt;
        var readThroughId = lastReadMessage.Id.ToString();

        var unreadIncomingMessages = db.ChatMessages
            .Where(message => message.ConversationId == conversationId)
            .Where(message => message.SenderId != userId && message.ReadAt == null);

        var messages = await unreadIncomingMessages
            .Where(message => message.SentAt < readThroughTime ||
                (message.SentAt == readThroughTime &&
                 string.Compare(message.Id.ToString(), readThroughId) <= 0))
            .ToListAsync(cancellationToken);

        var unreadMessageNotifications = db.Notifications
            .Where(notification => notification.RecipientUserId == userId)
            .Where(notification => notification.ConversationId == conversationId)
            .Where(notification => notification.ReadAt == null && notification.Message != null);

        var notifications = await unreadMessageNotifications
            .Where(notification => notification.Message!.SentAt < readThroughTime ||
                (notification.Message.SentAt == readThroughTime &&
                 string.Compare(notification.Message.Id.ToString(), readThroughId) <= 0))
            .ToListAsync(cancellationToken);

        var readAt = DateTime.UtcNow;
        foreach (var message in messages)
        {
            message.ReadAt = readAt;
        }

        foreach (var notification in notifications)
        {
            notification.ReadAt = readAt;
        }

        await db.SaveChangesAsync(cancellationToken);
        return messages;
    }

    public void Add(Conversation conversation)
    {
        db.Conversations.Add(conversation);
    }

    public void Add(ChatMessage message)
    {
        db.ChatMessages.Add(message);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return db.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<Conversation> ParticipantConversations(string userId) =>
        db.Conversations.AsNoTracking().Where(c => c.BuyerId == userId || c.SellerId == userId);
}
