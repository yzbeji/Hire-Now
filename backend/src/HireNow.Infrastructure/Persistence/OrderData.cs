using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class OrderData(HireNowDbContext db) : IOrderData
{
    public Task<Listing?> FindPublishedListingAsync(int listingId, CancellationToken cancellationToken) =>
        db.Listings.SingleOrDefaultAsync(
            listing => listing.Id == listingId && listing.Status == ListingStatus.Published,
            cancellationToken);

    public Task<bool> HasOpenOrderAsync(int listingId, string buyerId, CancellationToken cancellationToken) =>
        db.Orders.AnyAsync(
            order => order.ListingId == listingId
                && order.BuyerId == buyerId
                && order.Status != OrderStatus.Declined
                && order.Status != OrderStatus.Cancelled
                && order.Status != OrderStatus.Completed,
            cancellationToken);

    public Task<Order?> FindAsync(int orderId, CancellationToken cancellationToken) =>
        db.Orders.Include(order => order.Listing)
            .SingleOrDefaultAsync(order => order.Id == orderId, cancellationToken);

    public async Task<IReadOnlyList<Order>> GetByBuyerAsync(string buyerId, CancellationToken cancellationToken)
    {
        return await db.Orders.AsNoTracking()
            .Include(order => order.Listing)
            .Where(order => order.BuyerId == buyerId)
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Order>> GetBySellerAsync(string sellerId, OrderStatus? status, CancellationToken cancellationToken)
    {
        var query = db.Orders.AsNoTracking().Include(order => order.Listing)
            .Where(order => order.SellerId == sellerId);

        if (status.HasValue)
        {
            query = query.Where(order => order.Status == status.Value);
        }

        return await query.OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasActivePayoutsAsync(string sellerId, CancellationToken cancellationToken) =>
        db.PayoutAccounts.AnyAsync(account => account.UserId == sellerId && account.Status == PayoutStatus.Active,
            cancellationToken);

    public Task<int> CountRequestedAsync(string sellerId, CancellationToken cancellationToken)
    {
        return db.Orders.CountAsync(order => order.SellerId == sellerId && order.Status == OrderStatus.Requested,
            cancellationToken);
    }

    public async Task<IReadOnlyList<Order>> GetHistoryOrdersAsync(string userId, string? filter, CancellationToken cancellationToken)
    {
        var query = db.Orders.AsNoTracking().Include(order => order.Listing)
            .Where(order => order.BuyerId == userId || order.SellerId == userId);

        if (filter == "active")
        {
            query = query.Where(order => order.Status == OrderStatus.Requested || order.Status == OrderStatus.Accepted
                || order.Status == OrderStatus.Paid || order.Status == OrderStatus.Delivered);
        }
        else if (filter == "completed")
        {
            query = query.Where(order => order.Status == OrderStatus.Completed);
        }
        else if (filter == "cancelled")
        {
            query = query.Where(order => order.Status == OrderStatus.Cancelled || order.Status == OrderStatus.Declined);
        }

        return await query.OrderByDescending(order => order.CreatedAt).ThenByDescending(order => order.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(int orderId, CancellationToken cancellationToken)
    {
        return await db.OrderStatusHistory.AsNoTracking().Where(item => item.OrderId == orderId)
            .OrderBy(item => item.ChangedAt).ThenBy(item => item.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(string[] userIds, CancellationToken cancellationToken)
    {
        var profiles = await db.Profiles.AsNoTracking().Where(profile => userIds.Contains(profile.UserId))
            .OrderBy(profile => profile.Id).ToListAsync(cancellationToken);
        return profiles.GroupBy(profile => profile.UserId).ToDictionary(group => group.Key, group => group.First().DisplayName);
    }

    public void AddHistory(OrderStatusHistory history)
    {
        db.OrderStatusHistory.Add(history);
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            // Forget the failed changes, so the next save in this request (for example the daily job's next order)
            // doesn't try to write them again.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    // Someone else changed the row first, or a unique index refused a duplicate (two deliveries at once).
    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 };

    public void Add(Order order) => db.Orders.Add(order);
    public void AddDelivery(OrderDelivery delivery) => db.OrderDeliveries.Add(delivery);

    public Task<DeliverySummary?> GetDeliveryAsync(int orderId, CancellationToken cancellationToken) =>
        db.OrderDeliveries.AsNoTracking().Where(delivery => delivery.OrderId == orderId)
            .Select(delivery => new DeliverySummary(delivery.Message, delivery.Link, delivery.FileName, delivery.FileSize,
                delivery.DeliveredAt))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<DeliveryFile?> GetDeliveryFileAsync(int orderId, CancellationToken cancellationToken) =>
        db.OrderDeliveries.AsNoTracking().Where(delivery => delivery.OrderId == orderId && delivery.FileContent != null)
            .Select(delivery => new DeliveryFile(delivery.FileName!, delivery.FileContentType!, delivery.FileContent!))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> GetDeliveredBeforeAsync(DateTime deliveredBefore, CancellationToken cancellationToken) =>
        await db.OrderDeliveries.AsNoTracking()
            .Where(delivery => delivery.Order!.Status == OrderStatus.Delivered && delivery.DeliveredAt <= deliveredBefore)
            .Select(delivery => delivery.OrderId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> GetCompletedWithoutPayoutAsync(CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking()
            .Where(order => order.Status == OrderStatus.Completed && order.StripeTransferId == null)
            .Select(order => order.Id).ToListAsync(cancellationToken);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
