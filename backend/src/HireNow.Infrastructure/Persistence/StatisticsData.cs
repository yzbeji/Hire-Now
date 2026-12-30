using HireNow.Application.Admin;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class StatisticsData(HireNowDbContext db) : IStatisticsData
{
    public async Task<IReadOnlyList<CategoryCount>> GetPublishedServicesByCategoryAsync(CancellationToken cancellationToken)
    {
        var counts = await db.Listings
            .AsNoTracking()
            .PubliclyVisible(db)
            .GroupBy(listing => listing.Category.Name)
            .Select(group => new { Category = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        return counts
            .OrderByDescending(count => count.Count)
            .ThenBy(count => count.Category)
            .Select(count => new CategoryCount(count.Category, count.Count))
            .ToArray();
    }

    public async Task<IReadOnlyDictionary<OrderStatus, int>> GetOrdersByStatusAsync(DateTime from, CancellationToken cancellationToken)
    {
        var counts = await db.Orders
            .Where(order => order.CreatedAt >= from)
            .GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        return counts.ToDictionary(count => count.Status, count => count.Count);
    }

    public async Task<IReadOnlyList<DateTime>> GetOrderCreationTimesAsync(DateTime from, CancellationToken cancellationToken) =>
        await db.Orders
            .Where(order => order.CreatedAt >= from)
            .Select(order => order.CreatedAt)
            .ToListAsync(cancellationToken);

    // The completion time is in the status history. An order still Completed now, that became Completed in the period.
    public async Task<IReadOnlyList<long>> GetCompletedOrderPricesAsync(DateTime from, CancellationToken cancellationToken) =>
        await db.Orders
            .Where(order => order.Status == OrderStatus.Completed
                && order.FinalPrice != null
                && db.OrderStatusHistory.Any(history => history.OrderId == order.Id
                    && history.Status == OrderStatus.Completed
                    && history.ChangedAt >= from))
            .Select(order => order.FinalPrice!.Value)
            .ToListAsync(cancellationToken);
}
