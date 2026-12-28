using HireNow.Domain.Enums;

namespace HireNow.Application.Admin;

public sealed record CategoryCount(string Category, int Count);

public interface IStatisticsData
{
    /// <summary>Services live in the marketplace right now, per category.</summary>
    Task<IReadOnlyList<CategoryCount>> GetPublishedServicesByCategoryAsync(CancellationToken cancellationToken);

    /// <summary>Orders created since <paramref name="from"/>, by their current status.</summary>
    Task<IReadOnlyDictionary<OrderStatus, int>> GetOrdersByStatusAsync(DateTime from, CancellationToken cancellationToken);

    /// <summary>When each order created since <paramref name="from"/> was created.</summary>
    Task<IReadOnlyList<DateTime>> GetOrderCreationTimesAsync(DateTime from, CancellationToken cancellationToken);

    /// <summary>The agreed price, in lei, of each order completed since <paramref name="from"/>.</summary>
    Task<IReadOnlyList<long>> GetCompletedOrderPricesAsync(DateTime from, CancellationToken cancellationToken);
}
