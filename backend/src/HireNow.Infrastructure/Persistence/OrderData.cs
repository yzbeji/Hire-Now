using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;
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

    public Task<int> CountRequestedAsync(string sellerId, CancellationToken cancellationToken)
    {
        return db.Orders.CountAsync(order => order.SellerId == sellerId && order.Status == OrderStatus.Requested,
            cancellationToken);
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public void Add(Order order) => db.Orders.Add(order);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
