using HireNow.Domain;

namespace HireNow.Api.Endpoints;

/// <summary>An order's status changes as the order page shows them, also used by the admin's view of a complaint (HN-32).</summary>
internal static class OrderTimelines
{
    public static StatusHistoryResponse[] Build(Order order, IEnumerable<OrderStatusHistory> history, IReadOnlyDictionary<string, string> names) =>
        history
            .OrderBy(item => item.ChangedAt)
            .Select(item => new StatusHistoryResponse(
                item.Status.ToString(),
                item.ChangedAt,
                item.ChangedBy,
                item.ChangedBy == order.BuyerId ? NameOf(names, order.BuyerId, "Buyer")
                    : item.ChangedBy == order.SellerId ? NameOf(names, order.SellerId, "Service provider")
                    : item.ChangedBy == "stripe" ? "Stripe"
                    : item.ChangedBy == "system" ? "System"
                    : NameOf(names, item.ChangedBy, item.ChangedBy)))
            .ToArray();

    private static string NameOf(IReadOnlyDictionary<string, string> names, string id, string fallback)
    {
        var name = names.GetValueOrDefault(id);
        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }
}
