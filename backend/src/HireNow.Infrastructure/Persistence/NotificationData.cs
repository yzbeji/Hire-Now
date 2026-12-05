using HireNow.Application.Notifications;
using HireNow.Domain;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class NotificationData(HireNowDbContext db) : INotificationData
{
    public void Add(Notification notification) => db.Notifications.Add(notification);

    public async Task<IReadOnlyList<Notification>> GetAsync(string userId, int limit, long? before, CancellationToken cancellationToken) =>
        await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == userId && (!before.HasValue || n.Id < before.Value))
            .OrderByDescending(n => n.Id).Take(limit).ToListAsync(cancellationToken);

    public Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken) =>
        db.Notifications.CountAsync(n => n.RecipientUserId == userId && n.ReadAt == null, cancellationToken);

    public Task<Notification?> FindAsync(long id, string userId, CancellationToken cancellationToken) =>
        db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientUserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Notification>> GetUnreadAsync(string userId, long throughId, CancellationToken cancellationToken) =>
        await db.Notifications.Where(n => n.RecipientUserId == userId && n.ReadAt == null && n.Id <= throughId)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
