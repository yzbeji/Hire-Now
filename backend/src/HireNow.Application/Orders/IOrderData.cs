using HireNow.Domain;

namespace HireNow.Application.Orders;

public interface IOrderData
{
    Task<Listing?> FindPublishedListingAsync(int listingId, CancellationToken cancellationToken);
    Task<bool> HasOpenOrderAsync(int listingId, string buyerId, CancellationToken cancellationToken);
    Task<Order?> FindAsync(int orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetByBuyerAsync(string buyerId, CancellationToken cancellationToken);
    void Add(Order order);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
