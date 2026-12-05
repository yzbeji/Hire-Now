using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Payments;

public sealed record PaymentSettings(string? FrontendUrl);

public sealed record CheckoutOutcome(OrderOutcomeKind Kind, string? Url = null, string? Detail = null);

public enum WebhookOutcomeKind { Done, Retry, NeedsAttention }

public sealed record WebhookOutcome(WebhookOutcomeKind Kind, string? Detail = null);

public sealed class PaymentService(IPaymentGateway gateway, IPayoutAccountData payouts, IOrderData orders,
                                   PaymentSettings settings)
{
    public const string NotConnected = "NotConnected";

    // The range Stripe can charge in RON, checked against the sandbox: at least 2 lei, at most 8 digits in bani.
    public const long MinimumPrice = 2;
    public const long MaximumPrice = 999_999;

    // Prices are stored in whole lei; Stripe charges in bani.
    private const long BaniPerLeu = 100;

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

        // shortcut: returns to the seller home page; point at a payouts page once the frontend has one.
        var page = $"{FrontendUrl}/seller";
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

        // shortcut: returns to the buyer home page; point at the order page once the frontend has one.
        var returnPage = $"{FrontendUrl}/buyer?order={order.Id}";
        var session = await gateway.CreateCheckoutAsync(new CheckoutRequest(order.Id, order.Listing?.Title ?? "HireNow order",
            price * BaniPerLeu, $"{returnPage}&payment=success", $"{returnPage}&payment=cancelled"), cancellationToken);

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
