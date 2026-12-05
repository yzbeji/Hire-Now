namespace HireNow.Application.Chat;

public interface IChatActivity
{
    bool IsActive(string userId, Guid conversationId);
}
