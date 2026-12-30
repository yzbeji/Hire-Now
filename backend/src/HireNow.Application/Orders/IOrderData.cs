using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Orders;

public interface IOrderData
{
    Task<Listing?> FindPublishedListingAsync(int listingId, CancellationToken cancellationToken);
    Task<bool> HasOpenOrderAsync(int listingId, string buyerId, CancellationToken cancellationToken);
    Task<Order?> FindAsync(int orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetByBuyerAsync(string buyerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetBySellerAsync(string sellerId, OrderStatus? status, CancellationToken cancellationToken);
    Task<bool> HasActivePayoutsAsync(string sellerId, CancellationToken cancellationToken);
    Task<int> CountRequestedAsync(string sellerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetHistoryOrdersAsync(string userId, string? filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(int orderId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(string[] userIds, CancellationToken cancellationToken);
    void Add(Order order);
    void AddDelivery(OrderDelivery delivery);

    /// <summary>The delivery without its file content, which can be up to 20 MB.</summary>
    Task<DeliverySummary?> GetDeliveryAsync(int orderId, CancellationToken cancellationToken);
    Task<DeliveryFile?> GetDeliveryFileAsync(int orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<int>> GetDeliveredBeforeAsync(DateTime deliveredBefore, CancellationToken cancellationToken);
    Task<IReadOnlyList<int>> GetCompletedWithoutPayoutAsync(CancellationToken cancellationToken);
    void AddHistory(OrderStatusHistory history);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record DeliverySummary(string Message, string? Link, string? FileName, long? FileSize, DateTime DeliveredAt);
public sealed record DeliveryFile(string FileName, string ContentType, byte[] Content);
