using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Payments;

/// <param name="PlatformFeePercent">HireNow's share of each order, kept back when the seller is paid.</param>
public sealed record PaymentSettings(string? FrontendUrl, decimal PlatformFeePercent = 10)
{
    /// <summary>HireNow's fee on a price in lei, in bani, rounded to the nearest ban.</summary>
    public long PlatformFeeMinor(long price) =>
        (long)Math.Round(price * PaymentService.BaniPerLeu * PlatformFeePercent / 100m, MidpointRounding.AwayFromZero);
}

public sealed record CheckoutOutcome(OrderOutcomeKind Kind, string? Url = null, string? Detail = null);

public enum WebhookOutcomeKind { Done, Retry, NeedsAttention }

public sealed record WebhookOutcome(WebhookOutcomeKind Kind, string? Detail = null);

/// <summary>Whether the seller was paid. Error says why not; the daily job tries again.</summary>
public sealed record PayoutOutcome(bool Paid, string? Error = null);

public sealed class PaymentService(IPaymentGateway gateway, IPayoutAccountData payouts, IOrderData orders,
                                   PaymentSettings settings)
{
    public const string NotConnected = "NotConnected";

    // The range Stripe can charge in RON, checked against the sandbox: at least 2 lei, at most 8 digits in bani.
    public const long MinimumPrice = 2;
    public const long MaximumPrice = 999_999;

    // Prices are stored in whole lei; Stripe charges in bani.
    public const long BaniPerLeu = 100;

    // Read only when a link is built, so webhooks keep working without it.
    private string FrontendUrl => settings.FrontendUrl is { Length: > 0 } url
        ? url.TrimEnd('/')
        : throw new InvalidOperationException("Frontend:BaseUrl is not configured.");

    public async Task<string> GetPayoutStatusAsync(string userId, CancellationToken cancellationToken)
    {
        var account = await payouts.FindByUserAsync(userId, cancellationToken);
        if (account is null)
        {
            return NotConnected;
        }

        // The seller can come back from onboarding before Stripe's webhook arrives.
        if (account.Status == PayoutStatus.Pending)
        {
            await RefreshAsync(account, cancellationToken);
        }

        return account.Status.ToString();
    }

    public async Task<string> StartOnboardingAsync(string userId, string email, CancellationToken cancellationToken)
    {
        var account = await payouts.FindByUserAsync(userId, cancellationToken);
        if (account is null)
        {
            account = new PayoutAccount
            {
                UserId = userId,
                StripeAccountId = await gateway.CreatePayoutAccountAsync(userId, email, cancellationToken),
            };

            // A concurrent request saved first; the gateway's idempotency key gave both the same Stripe account.
            if (!await payouts.TryAddAsync(account, cancellationToken))
            {
                account = (await payouts.FindByUserAsync(userId, cancellationToken))!;
            }
        }

        var page = $"{FrontendUrl}/seller/payouts";
        return await gateway.CreateOnboardingLinkAsync(account.StripeAccountId, $"{page}?payouts=done",
            $"{page}?payouts=expired", cancellationToken);
    }

    public async Task<CheckoutOutcome> StartCheckoutAsync(int orderId, string buyerId, CancellationToken cancellationToken)
    {
        var order = await orders.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return new(OrderOutcomeKind.NotFound);
        }

        if (order.BuyerId != buyerId)
        {
            return new(OrderOutcomeKind.Forbidden);
        }

        if (order.Status != OrderStatus.Accepted || order.FinalPrice is not { } price)
        {
            return new(OrderOutcomeKind.Conflict, Detail: "Only accepted orders can be paid.");
        }

        // Close the previous checkout so a buyer with two tabs can't pay twice.
        if (order.StripeCheckoutSessionId is { } previous && !await gateway.TryCloseCheckoutAsync(previous, cancellationToken))
        {
            return new(OrderOutcomeKind.Conflict, Detail: "This order is already paid. It will update in a moment.");
        }

        if (price is < MinimumPrice or > MaximumPrice)
        {
            return new(OrderOutcomeKind.Conflict, Detail: $"Stripe can only charge between {MinimumPrice} and {MaximumPrice} lei.");
        }

        var orderPage = $"{FrontendUrl}/orders/{order.Id}";
        var session = await gateway.CreateCheckoutAsync(new CheckoutRequest(order.Id, order.Listing?.Title ?? "HireNow order",
            price * BaniPerLeu, $"{orderPage}?payment=success", $"{orderPage}?payment=cancelled"), cancellationToken);

        order.StripeCheckoutSessionId = session.Id;
        if (!await orders.TrySaveChangesAsync(cancellationToken))
        {
            // Another checkout or a withdrawal won the race, so this session must never be paid.
            await gateway.TryCloseCheckoutAsync(session.Id, cancellationToken);
            return new(OrderOutcomeKind.Conflict, Detail: "The order has changed. Refresh and try again.");
        }

        return new(OrderOutcomeKind.Success, session.Url);
    }

    public async Task<WebhookOutcome> HandleAsync(PaymentEvent paymentEvent, CancellationToken cancellationToken)
    {
        switch (paymentEvent)
        {
            case CheckoutPaid paid:
                return await MarkPaidAsync(paid, cancellationToken);

            case PayoutAccountChanged changed:
                var account = await payouts.FindByStripeAccountAsync(changed.StripeAccountId, cancellationToken);
                if (account is not null)
                {
                    await RefreshAsync(account, cancellationToken);
                }

                return new(WebhookOutcomeKind.Done);

            default:
                return new(WebhookOutcomeKind.Done);
        }
    }

    private async Task<WebhookOutcome> MarkPaidAsync(CheckoutPaid paid, CancellationToken cancellationToken)
    {
        var order = await orders.FindAsync(paid.OrderId, cancellationToken);
        if (order is null)
        {
            return new(WebhookOutcomeKind.NeedsAttention, $"Checkout {paid.SessionId} was paid for unknown order {paid.OrderId}.");
        }

        if (!OrderTransitions.IsAllowed(order.Status, OrderStatus.Paid))
        {
            // Stripe delivers events at least once, so a replay of the payment we already recorded is expected.
            var history = await orders.GetStatusHistoryAsync(order.Id, cancellationToken);
            return order.StripeCheckoutSessionId == paid.SessionId && history.Any(item => item.Status == OrderStatus.Paid)
                ? new(WebhookOutcomeKind.Done)
                : new(WebhookOutcomeKind.NeedsAttention,
                    $"Order {order.Id} was paid by checkout {paid.SessionId} while {order.Status}. Refund it in the Stripe Dashboard.");
        }

        order.Status = OrderStatus.Paid;
        order.StripeCheckoutSessionId = paid.SessionId;
        order.StripePaymentIntentId = paid.PaymentIntentId;
        orders.AddHistory(new OrderStatusHistory { Order = order, Status = order.Status, ChangedAt = DateTime.UtcNow, ChangedBy = "stripe" });

        // A concurrent duplicate won the race; Stripe retries this one and it then hits the replay branch.
        return await orders.TrySaveChangesAsync(cancellationToken)
            ? new(WebhookOutcomeKind.Done)
            : new(WebhookOutcomeKind.Retry);
    }

    /// <summary>The seller's share in bani: the price minus the platform fee, rounded to the nearest ban.</summary>
    public long SellerShareMinor(long price) => price * BaniPerLeu - settings.PlatformFeeMinor(price);

    /// <summary>Pays the seller of a completed order, once. Called on approval and again by the daily job.</summary>
    public async Task<PayoutOutcome> PaySellerAsync(Order order, CancellationToken cancellationToken)
    {
        if (order.StripeTransferId is not null)
        {
            return new(true);
        }

        if (order.Status != OrderStatus.Completed || order.FinalPrice is not { } price)
        {
            return new(false, $"Order {order.Id} is {order.Status}, so its seller can't be paid yet.");
        }

        if (order.StripePaymentIntentId is not { } paymentIntentId)
        {
            return new(false, $"Order {order.Id} has no recorded payment.");
        }

        var account = await payouts.FindByUserAsync(order.SellerId, cancellationToken);
        if (account is null)
        {
            return new(false, $"The seller of order {order.Id} has no payout account.");
        }

        var result = await gateway.TransferToSellerAsync(
            new TransferRequest(order.Id, account.StripeAccountId, SellerShareMinor(price), paymentIntentId), cancellationToken);
        if (result.TransferId is null)
        {
            return new(false, $"Paying the seller of order {order.Id} failed: {result.Error}");
        }

        order.StripeTransferId = result.TransferId;
        // If this save fails, the next try finds the same transfer in Stripe instead of paying again.
        return await orders.TrySaveChangesAsync(cancellationToken)
            ? new(true)
            : new(false, $"Order {order.Id} changed while its seller was being paid.");
    }

    private async Task RefreshAsync(PayoutAccount account, CancellationToken cancellationToken)
    {
        var status = await gateway.CanReceivePayoutsAsync(account.StripeAccountId, cancellationToken)
            ? PayoutStatus.Active
            : PayoutStatus.Pending;
        if (status != account.Status)
        {
            account.Status = status;
            await payouts.SaveChangesAsync(cancellationToken);
        }
    }
}
