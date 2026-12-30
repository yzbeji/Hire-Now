using HireNow.Application.Payments;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Admin;

public sealed record UsersByRole(int Sellers, int Buyers, int Admins, int WithoutRole);

/// <summary>One point of the trend chart: what happened from <see cref="Start"/> until the next point.</summary>
public sealed record TrendPoint(DateTime Start, int SignUps, int Orders);

public sealed record PlatformStatistics(
    int Days,
    DateTime From,
    DateTime To,
    int TotalUsers,
    UsersByRole UsersByRole,
    int NewSignUps,
    IReadOnlyList<CategoryCount> PublishedServicesByCategory,
    IReadOnlyDictionary<string, int> OrdersByStatus,
    int CompletedOrders,
    long CompletedOrdersValue,
    decimal PlatformFees,
    string TrendInterval,
    IReadOnlyList<TrendPoint> Trend);

/// <summary>The admin dashboard's figures (HN-31). Users come from Keycloak, everything else from the database.</summary>
public sealed class StatisticsService(IStatisticsData data, IUserDirectory directory, PaymentSettings payments)
{
    public static readonly int[] AllowedDays = [7, 30, 90];

    public async Task<PlatformStatistics> GetAsync(int days, DateTime now, CancellationToken cancellationToken)
    {
        if (!AllowedDays.Contains(days))
        {
            throw new ArgumentOutOfRangeException(nameof(days), days, "Choose 7, 30 or 90 days.");
        }

        var from = now.AddDays(-days);

        var users = await directory.GetAllAsync(cancellationToken);
        var services = await data.GetPublishedServicesByCategoryAsync(cancellationToken);
        var ordersByStatus = await data.GetOrdersByStatusAsync(from, cancellationToken);
        var orderTimes = await data.GetOrderCreationTimesAsync(from, cancellationToken);
        var completedPrices = await data.GetCompletedOrderPricesAsync(from, cancellationToken);

        var signUpTimes = users.Select(user => user.CreatedAt).OfType<DateTime>().Where(created => created >= from && created <= now).ToArray();
        var feesMinor = completedPrices.Sum(payments.PlatformFeeMinor);

        // Daily points for a week, weekly points otherwise, so the chart always has enough points to show a trend.
        var step = days == 7 ? TimeSpan.FromDays(1) : TimeSpan.FromDays(7);
        var trend = new List<TrendPoint>();
        for (var start = from; start < now; start += step)
        {
            var end = start + step < now ? start + step : now.AddTicks(1);
            trend.Add(new TrendPoint(
                start,
                signUpTimes.Count(time => time >= start && time < end),
                orderTimes.Count(time => time >= start && time < end)));
        }

        return new PlatformStatistics(
            days,
            from,
            now,
            users.Count,
            new UsersByRole(
                users.Count(user => user.Role == AccountRoles.Seller),
                users.Count(user => user.Role == AccountRoles.Buyer),
                users.Count(user => user.Role == AccountRoles.Admin),
                users.Count(user => user.Role is null)),
            signUpTimes.Length,
            services,
            // Every status is listed, with 0 where there are none, so the dashboard's chart keeps the same bars.
            Enum.GetValues<OrderStatus>().ToDictionary(status => status.ToString(), status => ordersByStatus.GetValueOrDefault(status)),
            completedPrices.Count,
            completedPrices.Sum(),
            feesMinor / (decimal)PaymentService.BaniPerLeu,
            days == 7 ? "day" : "week",
            trend);
    }
}
