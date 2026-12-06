using HireNow.Application.Notifications;
using HireNow.Application.Payments;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Orders;

public sealed record ProofFile(string FileName, string ContentType, byte[] Content);
public sealed record DeliverInput(string? Message, string? Link, ProofFile? File);

/// <summary>What happened to the seller's money after an approval. Null when nothing was approved.</summary>
public sealed record ApproveOutcome(OrderOutcome Order, PayoutOutcome? Payout = null);

/// <summary>What the daily job did, plus the payouts that still failed, for the log.</summary>
public sealed record AutoCompleteOutcome(int Completed, int Paid, IReadOnlyList<string> Errors);

/// <summary>HN-22: the seller delivers proof, the buyer approves, and the money held since payment goes to the seller.</summary>
public sealed class DeliveryService(IOrderData data, NotificationService notifications, PaymentService payments)
{
    /// <summary>A delivered order the buyer hasn't answered completes on its own after this long.</summary>
    public static readonly TimeSpan AutoCompleteAfter = TimeSpan.FromDays(3);

    public async Task<OrderOutcome> DeliverAsync(int orderId, string sellerId, DeliverInput input,
                                                 CancellationToken cancellationToken)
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

        if (!OrderTransitions.IsAllowed(order.Status, OrderStatus.Delivered))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "Only paid orders can be marked as delivered.");
        }

        var errors = Validate(input);
        if (errors.Count > 0)
        {
            return new(OrderOutcomeKind.Validation, Errors: errors);
        }

        data.AddDelivery(new OrderDelivery
        {
            Order = order,
            Message = input.Message!.Trim(),
            Link = string.IsNullOrWhiteSpace(input.Link) ? null : input.Link.Trim(),
            FileName = input.File?.FileName,
            FileContentType = input.File?.ContentType,
            FileSize = input.File?.Content.LongLength,
            FileContent = input.File?.Content,
        });
        order.Status = OrderStatus.Delivered;
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = sellerId });
        var notification = notifications.AddForOrder(order, order.BuyerId, "OrderDelivered", "Your order was delivered");

        if (!await data.TrySaveChangesAsync(cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "The order has changed. Refresh and try again.");
        }

        await notifications.PublishAsync(notification);
        return new(OrderOutcomeKind.Success, order, order.Listing);
    }

    public async Task<ApproveOutcome> ApproveAsync(int orderId, string buyerId, CancellationToken cancellationToken)
    {
        var order = await data.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return new(new(OrderOutcomeKind.NotFound));
        }

        if (order.BuyerId != buyerId)
        {
            return new(new(OrderOutcomeKind.Forbidden));
        }

        if (!OrderTransitions.IsAllowed(order.Status, OrderStatus.Completed))
        {
            return new(new(OrderOutcomeKind.Conflict, Detail: "Only delivered orders can be approved."));
        }

        var completed = await CompleteAsync(order, buyerId, cancellationToken);
        if (!completed)
        {
            return new(new(OrderOutcomeKind.Conflict, Detail: "The order has changed. Refresh and try again."));
        }

        // The order stays completed even if Stripe fails now; the daily job pays the seller later.
        var payout = await payments.PaySellerAsync(order, cancellationToken);
        return new(new(OrderOutcomeKind.Success, order, order.Listing), payout);
    }

    /// <summary>Run daily: completes orders delivered more than 3 days ago, then retries every unpaid seller.</summary>
    public async Task<AutoCompleteOutcome> AutoCompleteAsync(DateTime now, CancellationToken cancellationToken)
    {
        var completed = 0;
        foreach (var orderId in await data.GetDeliveredBeforeAsync(now - AutoCompleteAfter, cancellationToken))
        {
            var order = await data.FindAsync(orderId, cancellationToken);
            if (order is not null && OrderTransitions.IsAllowed(order.Status, OrderStatus.Completed)
                && await CompleteAsync(order, "system", cancellationToken))
            {
                completed++;
            }
        }

        var paid = 0;
        var errors = new List<string>();
        foreach (var orderId in await data.GetCompletedWithoutPayoutAsync(cancellationToken))
        {
            var order = await data.FindAsync(orderId, cancellationToken);
            if (order is null)
            {
                continue;
            }

            var payout = await payments.PaySellerAsync(order, cancellationToken);
            if (payout.Paid)
            {
                paid++;
            }
            else
            {
                errors.Add(payout.Error!);
            }
        }

        return new(completed, paid, errors);
    }

    public async Task<DeliveryFile?> GetProofFileAsync(int orderId, string userId, CancellationToken cancellationToken)
    {
        var order = await data.FindAsync(orderId, cancellationToken);
        if (order is null || (order.BuyerId != userId && order.SellerId != userId))
        {
            return null;
        }

        return await data.GetDeliveryFileAsync(orderId, cancellationToken);
    }

    private async Task<bool> CompleteAsync(Order order, string changedBy, CancellationToken cancellationToken)
    {
        order.Status = OrderStatus.Completed;
        data.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = changedBy });
        var title = changedBy == "system" ? "Your order was completed automatically" : "The buyer approved your delivery";
        var toSeller = notifications.AddForOrder(order, order.SellerId, "OrderCompleted", title);
        var toBuyer = changedBy == "system"
            ? notifications.AddForOrder(order, order.BuyerId, "OrderCompleted", "Your order was completed automatically")
            : null;

        if (!await data.TrySaveChangesAsync(cancellationToken))
        {
            return false;
        }

        await notifications.PublishAsync(toSeller);
        if (toBuyer is not null)
        {
            await notifications.PublishAsync(toBuyer);
        }

        return true;
    }

    private static Dictionary<string, string[]> Validate(DeliverInput input)
    {
        var errors = new Dictionary<string, string[]>();
        var message = input.Message?.Trim() ?? string.Empty;
        if (message.Length == 0)
        {
            errors["message"] = ["Add a message for the buyer."];
        }
        else if (message.Length > 2000)
        {
            errors["message"] = ["Message must be 2000 characters or fewer."];
        }

        var link = input.Link?.Trim();
        if (!string.IsNullOrEmpty(link) &&
            (link.Length > 2048 || !Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
        {
            errors["link"] = ["Enter a full web address that starts with http:// or https://."];
        }

        if (input.File is { } file)
        {
            if (file.Content.Length == 0)
            {
                errors["file"] = ["The file is empty."];
            }
            else if (file.Content.Length > OrderDelivery.MaxFileBytes)
            {
                errors["file"] = ["The file must be 20 MB or smaller."];
            }
        }

        if (input.File is null && string.IsNullOrEmpty(link))
        {
            errors["proof"] = ["Add a file or a link as proof of the work."];
        }

        return errors;
    }
}
