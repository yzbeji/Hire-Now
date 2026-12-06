using HireNow.Application.Payments;
using HireNow.Domain;
using HireNow.Domain.Enums;
using HireNow.Application.Notifications;

namespace HireNow.Application.Orders;

public enum OrderOutcomeKind { Success, NotFound, Forbidden, Validation, Conflict }

public sealed record OrderOutcome(OrderOutcomeKind Kind,
                                  Order? Order = null,
                                  Listing? Listing = null,
                                  Dictionary<string, string[]>? Errors = null,
                                  string? Detail = null);

public sealed record CreateOrderInput(string? Message, decimal? Budget, DateTime? PreferredDate);
public sealed record AcceptOrderInput(long? FinalPrice, DateOnly? DeliveryDate);

public sealed class OrderService(IOrderData data, NotificationService notifications, IPaymentGateway payments)
{
    public Task<IReadOnlyList<Order>> GetHistoryOrdersAsync(string userId, string? filter, CancellationToken cancellationToken)
    {
        return data.GetHistoryOrdersAsync(userId, filter, cancellationToken);
    }

    public async Task<Order?> FindVisibleOrderAsync(int orderId, string userId, CancellationToken cancellationToken)
    {
        var order = await data.FindAsync(orderId, cancellationToken);
        if (order is null || (order.BuyerId != userId && order.SellerId != userId))
        {
            return null;
        }

        return order;
    }

    public Task<DeliverySummary?> GetDeliveryAsync(int orderId, CancellationToken cancellationToken)
    {
        return data.GetDeliveryAsync(orderId, cancellationToken);
    }

    public Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(int orderId, CancellationToken cancellationToken)
    {
        return data.GetStatusHistoryAsync(orderId, cancellationToken);
    }

    public Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(string[] userIds, CancellationToken cancellationToken)
    {
        return data.GetDisplayNamesAsync(userIds, cancellationToken);
    }

    public Task<IReadOnlyList<Order>> GetByBuyerAsync(string buyerId, CancellationToken cancellationToken)
    {
        return data.GetByBuyerAsync(buyerId, cancellationToken);
    }

    public Task<IReadOnlyList<Order>> GetBySellerAsync(string sellerId, OrderStatus? status, CancellationToken cancellationToken)
    {
        return data.GetBySellerAsync(sellerId, status, cancellationToken);
    }

    public Task<int> CountRequestedAsync(string sellerId, CancellationToken cancellationToken)
    {
        return data.CountRequestedAsync(sellerId, cancellationToken);
    }

    public async Task<OrderOutcome> AcceptAsync(int orderId, string sellerId, AcceptOrderInput input,
                                               CancellationToken cancellationToken)
    {
        var found = await FindSellerRequestAsync(orderId, sellerId, cancellationToken);

        if (found.Kind != OrderOutcomeKind.Success)
        {
            return found;
        }

        if (!await data.HasActivePayoutsAsync(sellerId, cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "Finish setting up payouts before accepting requests.");
        }

        var order = found.Order!;
        var listing = order.Listing!;
        var errors = new Dictionary<string, string[]>();

        if (!input.FinalPrice.HasValue || input.FinalPrice < listing.MinimumPrice || input.FinalPrice > listing.MaximumPrice)
        {
            errors["finalPrice"] = ["Final price must be within the listing's price range."];
        }
        else if (input.FinalPrice < PaymentService.MinimumPrice || input.FinalPrice > PaymentService.MaximumPrice)
        {
            errors["finalPrice"] = [$"Final price must be between {PaymentService.MinimumPrice} and {PaymentService.MaximumPrice} lei, the range Stripe can charge."];
        }

        if (!input.DeliveryDate.HasValue || input.DeliveryDate < DateOnly.FromDateTime(DateTime.UtcNow))
        {
            errors["deliveryDate"] = ["Delivery date is required and cannot be in the past (UTC)."];
        }

        if (errors.Count > 0)
        {
            return new(OrderOutcomeKind.Validation, Errors: errors);
        }

        order.FinalPrice = input.FinalPrice;
        order.DeliveryDate = input.DeliveryDate;
        order.Status = OrderStatus.Accepted;
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = sellerId });
        var notification = notifications.AddForOrder(order, order.BuyerId, "RequestAccepted", "Your request was accepted");

        if (!await data.TrySaveChangesAsync(cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "The request has changed. Refresh and try again.");
        }

        await notifications.PublishAsync(notification);
        return new(OrderOutcomeKind.Success, order, listing);
    }

    public async Task<OrderOutcome> DeclineAsync(int orderId, string sellerId, string? reason,
                                                CancellationToken cancellationToken)
    {
        var found = await FindSellerRequestAsync(orderId, sellerId, cancellationToken);

        if (found.Kind != OrderOutcomeKind.Success)
        {
            return found;
        }

        var trimmedReason = reason?.Trim();
        if (trimmedReason?.Length > 2000)
        {
            return new(OrderOutcomeKind.Validation,
                Errors: new Dictionary<string, string[]> { ["reason"] = ["Reason must be 2000 characters or fewer."] });
        }

        var order = found.Order!;
        order.DeclineReason = string.IsNullOrEmpty(trimmedReason) ? null : trimmedReason;
        order.Status = OrderStatus.Declined;
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = sellerId });
        var notification = notifications.AddForOrder(order, order.BuyerId, "RequestDeclined", "Your request was declined");

        if (!await data.TrySaveChangesAsync(cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "The request has changed. Refresh and try again.");
        }

        await notifications.PublishAsync(notification);
        return new(OrderOutcomeKind.Success, order, order.Listing);
    }

    private async Task<OrderOutcome> FindSellerRequestAsync(int orderId, string sellerId, CancellationToken cancellationToken)
    {
        var order = await data.FindAsync(orderId, cancellationToken);

        if (order is null)
        {
            return new(OrderOutcomeKind.NotFound);
        }

        if (order.SellerId != sellerId)
        {
            return new(OrderOutcomeKind.Forbidden);
        }

        if (order.Status != OrderStatus.Requested)
        {
            return new(OrderOutcomeKind.Conflict, Detail: "Only requested orders can be accepted or declined.");
        }

        return new(OrderOutcomeKind.Success, order, order.Listing);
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
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = order.CreatedAt, ChangedBy = buyerId });
        var notification = notifications.AddForOrder(order, order.SellerId, "NewRequest", "New service request");
        await data.SaveChangesAsync(cancellationToken);
        await notifications.PublishAsync(notification);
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

        // An open checkout would still take the buyer's money after the order is cancelled.
        if (order.StripeCheckoutSessionId is { } session && !await payments.TryCloseCheckoutAsync(session, cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Order: order,
                Detail: "This order is already paid. It will update in a moment.");
        }

        order.Status = OrderStatus.Cancelled;
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = buyerId });
        var notification = notifications.AddForOrder(order, order.SellerId, "RequestWithdrawn", "A request was withdrawn");
        if (!await data.TrySaveChangesAsync(cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "The request has changed. Refresh and try again.");
        }
        await notifications.PublishAsync(notification);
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
