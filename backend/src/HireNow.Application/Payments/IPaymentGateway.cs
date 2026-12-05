namespace HireNow.Application.Payments;

/// <summary>The payment provider (Stripe). Amounts are in the currency's smallest unit (bani).</summary>
public interface IPaymentGateway
{
    Task<string> CreatePayoutAccountAsync(string userId, string email, CancellationToken cancellationToken);
    Task<string> CreateOnboardingLinkAsync(string accountId, string returnUrl, string refreshUrl, CancellationToken cancellationToken);
    Task<bool> CanReceivePayoutsAsync(string accountId, CancellationToken cancellationToken);
    Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken);

    /// <summary>Expires an open checkout session. False when it was already paid.</summary>
    Task<bool> TryCloseCheckoutAsync(string sessionId, CancellationToken cancellationToken);

    /// <summary>False when the signature is invalid. The event is null when it is valid but not one we handle.</summary>
    bool TryParseWebhook(string payload, string? signature, out PaymentEvent? paymentEvent);
}

public sealed record CheckoutRequest(int OrderId, string Title, long AmountMinor, string SuccessUrl, string CancelUrl);
public sealed record CheckoutSession(string Id, string Url);

public abstract record PaymentEvent;
public sealed record CheckoutPaid(int OrderId, string SessionId, string? PaymentIntentId) : PaymentEvent;
public sealed record PayoutAccountChanged(string StripeAccountId) : PaymentEvent;
