using HireNow.Domain;

namespace HireNow.Application.Notifications;

public interface INotificationData
{
    void Add(Notification notification);
    Task<IReadOnlyList<Notification>> GetAsync(string userId, int limit, long? before, CancellationToken cancellationToken);
    Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken);
    Task<Notification?> FindAsync(long id, string userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Notification>> GetUnreadAsync(string userId, long throughId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
