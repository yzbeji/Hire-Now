using System.Collections.Concurrent;
using HireNow.Application.Chat;

namespace HireNow.Api.Hubs;

// Matches the existing in-process SignalR lifetime. Track connections, not just users, for multiple tabs.
public sealed class ChatActivity : IChatActivity
{
    private readonly ConcurrentDictionary<string, (string UserId, Guid ConversationId)> _connections = new();

    public bool IsActive(string userId, Guid conversationId) =>
        _connections.Values.Any(value => value.UserId == userId && value.ConversationId == conversationId);

    public void Set(string connectionId, string userId, Guid? conversationId)
    {
        if (conversationId.HasValue) _connections[connectionId] = (userId, conversationId.Value);
        else _connections.TryRemove(connectionId, out _);
    }
}
