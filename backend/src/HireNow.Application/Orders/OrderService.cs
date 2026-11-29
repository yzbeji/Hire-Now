using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Orders;

public enum OrderOutcomeKind { Success, NotFound, Forbidden, Validation, Conflict }

public sealed record OrderOutcome(OrderOutcomeKind Kind,
                                  Order? Order = null,
                                  Listing? Listing = null,
                                  Dictionary<string, string[]>? Errors = null,
                                  string? Detail = null);

public sealed record CreateOrderInput(string? Message, decimal? Budget, DateTime? PreferredDate);

public sealed class OrderService(IOrderData data)
{
    public Task<IReadOnlyList<Order>> GetByBuyerAsync(string buyerId, CancellationToken cancellationToken)
    {
        return data.GetByBuyerAsync(buyerId, cancellationToken);
    }

    public async Task<OrderOutcome> CreateAsync(int listingId, CreateOrderInput input,
                                                string buyerId, CancellationToken cancellationToken)
    {
        var listing = await data.FindPublishedListingAsync(listingId, cancellationToken);

        if (listing is null)
        {
            return new(OrderOutcomeKind.NotFound);
        }

        if (listing.UserId == buyerId)
        {
            return new(OrderOutcomeKind.Forbidden);
        }

        var errors = Validate(input);

        if (errors.Count > 0)
        {
            return new(OrderOutcomeKind.Validation, Errors: errors);
        }

        if (await data.HasOpenOrderAsync(listingId, buyerId, cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict,
                Detail: "You already have an open request for this service.");
        }

        var order = new Order
        {
            ListingId = listing.Id,
            Listing = listing,
            BuyerId = buyerId,
            SellerId = listing.UserId,
            Requirements = input.Message!.Trim(),
            DesiredDeadline = input.PreferredDate,
            Budget = input.Budget,
        };

        data.Add(order);
        await data.SaveChangesAsync(cancellationToken);
        return new(OrderOutcomeKind.Success, order, listing);
    }

    public async Task<OrderOutcome> WithdrawAsync(int orderId, string buyerId,
                                                  CancellationToken cancellationToken)
    {
        var order = await data.FindAsync(orderId, cancellationToken);

        if (order is null)
        {
            return new(OrderOutcomeKind.NotFound);
        }

        if (order.BuyerId != buyerId)
        {
            return new(OrderOutcomeKind.Forbidden);
        }

        if (order.Status is not OrderStatus.Requested and not OrderStatus.Accepted ||
            !OrderTransitions.IsAllowed(order.Status, OrderStatus.Cancelled))
        {
            return new(OrderOutcomeKind.Conflict,
                Order: order,
                Detail: "Only unpaid requests can be withdrawn.");
        }

        order.Status = OrderStatus.Cancelled;
        await data.SaveChangesAsync(cancellationToken);
        return new(OrderOutcomeKind.Success, order, order.Listing);
    }

    private static Dictionary<string, string[]> Validate(CreateOrderInput input)
    {
        var errors = new Dictionary<string, string[]>();
        var requirements = input.Message?.Trim() ?? string.Empty;

        if (requirements.Length == 0)
        {
            errors["message"] = ["Requirements are required."];
        }
        else if (requirements.Length > 2000)
        {
            errors["message"] = ["Requirements must be 2000 characters or fewer."];
        }

        if (input.Budget is <= 0)
        {
            errors["budget"] = ["Budget must be greater than zero."];
        }
        else if (input.Budget is > 9999999999999999.99m ||
                 (input.Budget.HasValue && decimal.Round(input.Budget.Value, 2) != input.Budget.Value))
        {
            errors["budget"] = ["Budget must have at most 16 digits before the decimal point and 2 after it."];
        }

        return errors;
    }
}
