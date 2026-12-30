using System.Globalization;
using System.Text.Json;
using HireNow.Application.Payments;
using Microsoft.Extensions.Configuration;
using Stripe;
using Stripe.Checkout;
using Stripe.Events;
using V2 = Stripe.V2.Core;

namespace HireNow.Infrastructure.Payments;

/// <summary>Stripe Connect with separate charges and transfers: the buyer pays the platform, which pays the seller later.</summary>
public sealed class StripePaymentGateway(Lazy<StripeClient> client, IConfiguration configuration) : IPaymentGateway
{
    public StripePaymentGateway(StripeClient stripe, IConfiguration configuration)
        : this(new Lazy<StripeClient>(stripe), configuration)
    {
    }

    // Created on the first call to Stripe, so order pages work locally before a Stripe key is set.
    private StripeClient stripe => client.Value;

    private const string Currency = "ron";

    // Tags our sessions in the Dashboard; Stripe asks for a random 8-letter suffix.
    private const string IntegrationIdentifier = "hirenow-order-checkout-qhvtzmkr";

    public async Task<string> CreatePayoutAccountAsync(string userId, string email, CancellationToken cancellationToken)
    {
        var account = await stripe.V2.Core.Accounts.CreateAsync(new V2.AccountCreateOptions
        {
            ContactEmail = email,
            // shortcut: every seller onboards as Romania-based; ask for the country if sellers abroad join.
            Identity = new() { Country = "ro" },
            Dashboard = "express",
            Defaults = new()
            {
                // The platform holds the money, so it carries the fees and any losses.
                Responsibilities = new() { FeesCollector = "application", LossesCollector = "application" },
            },
            Configuration = new()
            {
                Recipient = new()
                {
                    Capabilities = new() { StripeBalance = new() { StripeTransfers = new() { Requested = true } } },
                },
            },
            Metadata = new() { ["userId"] = userId },
        }, new RequestOptions { IdempotencyKey = $"payout-account-{userId}" }, cancellationToken);
        return account.Id;
    }

    public async Task<string> CreateOnboardingLinkAsync(string accountId, string returnUrl, string refreshUrl,
                                                        CancellationToken cancellationToken)
    {
        var link = await stripe.V2.Core.AccountLinks.CreateAsync(new V2.AccountLinkCreateOptions
        {
            Account = accountId,
            UseCase = new()
            {
                Type = "account_onboarding",
                AccountOnboarding = new() { ReturnUrl = returnUrl, RefreshUrl = refreshUrl },
            },
        }, cancellationToken: cancellationToken);
        return link.Url;
    }

    public async Task<bool> CanReceivePayoutsAsync(string accountId, CancellationToken cancellationToken)
    {
        var account = await stripe.V2.Core.Accounts.GetAsync(accountId,
            new V2.AccountGetOptions { Include = ["configuration.recipient"] }, cancellationToken: cancellationToken);
        return account.Configuration?.Recipient?.Capabilities?.StripeBalance?.StripeTransfers?.Status == "active";
    }

    public async Task<Application.Payments.CheckoutSession> CreateCheckoutAsync(CheckoutRequest request,
                                                                               CancellationToken cancellationToken)
    {
        var orderId = request.OrderId.ToString(CultureInfo.InvariantCulture);
        var session = await stripe.V1.Checkout.Sessions.CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = orderId,
            Metadata = new() { ["orderId"] = orderId },
            LineItems =
            [
                new()
                {
                    Quantity = 1,
                    PriceData = new()
                    {
                        Currency = Currency,
                        UnitAmount = request.AmountMinor,
                        ProductData = new() { Name = request.Title },
                    },
                },
            ],
            // Links the charge to the transfer HN-22 makes once the buyer approves.
            PaymentIntentData = new() { TransferGroup = $"order-{orderId}", Metadata = new() { ["orderId"] = orderId } },
            SuccessUrl = request.SuccessUrl,
            CancelUrl = request.CancelUrl,
            IntegrationIdentifier = IntegrationIdentifier,
        }, cancellationToken: cancellationToken);
        return new(session.Id, session.Url);
    }

    public async Task<bool> TryCloseCheckoutAsync(string sessionId, CancellationToken cancellationToken)
    {
        var session = await stripe.V1.Checkout.Sessions.GetAsync(sessionId, cancellationToken: cancellationToken);
        if (session.Status == "complete")
        {
            return false;
        }

        if (session.Status != "open")
        {
            return true;
        }

        try
        {
            await stripe.V1.Checkout.Sessions.ExpireAsync(sessionId, cancellationToken: cancellationToken);
            return true;
        }
        catch (StripeException)
        {
            // The buyer finished paying between the two calls.
            session = await stripe.V1.Checkout.Sessions.GetAsync(sessionId, cancellationToken: cancellationToken);
            return session.Status != "complete";
        }
    }

    public async Task<TransferResult> TransferToSellerAsync(TransferRequest request, CancellationToken cancellationToken)
    {
        var transferGroup = $"order-{request.OrderId.ToString(CultureInfo.InvariantCulture)}";
        try
        {
            // An earlier try may have reached Stripe without us saving the result, so look before paying.
            var existing = await stripe.V1.Transfers.ListAsync(new TransferListOptions { TransferGroup = transferGroup, Limit = 1 },
                cancellationToken: cancellationToken);
            if (existing.Data.FirstOrDefault() is { } paid)
            {
                return new(paid.Id);
            }

            // Tying the transfer to the buyer's charge lets it go out before that money is available on the balance.
            var paymentIntent = await stripe.V1.PaymentIntents.GetAsync(request.PaymentIntentId, cancellationToken: cancellationToken);
            var transfer = await stripe.V1.Transfers.CreateAsync(new TransferCreateOptions
            {
                Amount = request.AmountMinor,
                Currency = Currency,
                Destination = request.DestinationAccountId,
                TransferGroup = transferGroup,
                SourceTransaction = paymentIntent.LatestChargeId,
                Metadata = new() { ["orderId"] = request.OrderId.ToString(CultureInfo.InvariantCulture) },
            }, new RequestOptions { IdempotencyKey = TransferIdempotencyKey(transferGroup, request) }, cancellationToken);
            return new(transfer.Id);
        }
        // No Stripe key yet counts as a failed transfer: the order shows Payout pending until Stripe is set up.
        catch (Exception exception) when (exception is StripeException or InvalidOperationException)
        {
            return new(null, exception.Message);
        }
    }

    // Stripe replays a failed request's error for the same key for 24 hours, and refuses the key with other parameters.
    // A key per destination, amount and day lets the daily retry try again, while two tries at the same moment
    // (an approval and the job) still get the same transfer. The transfer group lookup above stops a second payment
    // on a later day.
    private static string TransferIdempotencyKey(string transferGroup, TransferRequest request) =>
        string.Create(CultureInfo.InvariantCulture,
            $"transfer-{transferGroup}-{request.DestinationAccountId}-{request.AmountMinor}-{DateTime.UtcNow:yyyyMMdd}");

    public bool TryParseWebhook(string payload, string? signature, out PaymentEvent? paymentEvent)
    {
        paymentEvent = null;
        if (string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var secret = configuration["Stripe:WebhookSecret"] is { Length: > 0 } configured
            ? configured
            : throw new InvalidOperationException("Stripe:WebhookSecret is not configured.");
        try
        {
            // In Stripe, thin events need their own event destination, which has its own signing secret.
            // `stripe listen` signs both kinds with one secret, so locally the thin one can be left out.
            paymentEvent = IsThinEvent(payload)
                ? ParseThinEvent(payload, signature,
                    configuration["Stripe:ThinWebhookSecret"] is { Length: > 0 } thin ? thin : secret)
                : ParseSnapshotEvent(payload, signature, secret);
            return true;
        }
        catch (Exception exception) when (exception is StripeException or JsonException)
        {
            return false;
        }
    }

    // Accounts v2 report changes as thin events, which only name the account that changed.
    private PaymentEvent? ParseThinEvent(string payload, string signature, string secret) =>
        stripe.ParseEventNotification(payload, signature, secret) switch
        {
            V2CoreAccountIncludingConfigurationRecipientCapabilityStatusUpdatedEventNotification changed =>
                new PayoutAccountChanged(changed.RelatedObject.Id),
            _ => null,
        };

    private static PaymentEvent? ParseSnapshotEvent(string payload, string signature, string secret)
    {
        // `stripe listen` sends events in the account's API version, which can differ from the SDK's.
        var stripeEvent = EventUtility.ConstructEvent(payload, signature, secret, throwOnApiVersionMismatch: false);
        return stripeEvent.Data.Object switch
        {
            // Delayed payment methods complete the session unpaid, then send async_payment_succeeded.
            Session session when stripeEvent.Type is EventTypes.CheckoutSessionCompleted
                                     or EventTypes.CheckoutSessionAsyncPaymentSucceeded
                                 && session.PaymentStatus != "unpaid"
                                 && int.TryParse(session.Metadata?.GetValueOrDefault("orderId"), CultureInfo.InvariantCulture, out var orderId) =>
                new CheckoutPaid(orderId, session.Id, session.PaymentIntentId),
            Account account when stripeEvent.Type == EventTypes.AccountUpdated => new PayoutAccountChanged(account.Id),
            _ => null,
        };
    }

    private static bool IsThinEvent(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.TryGetProperty("object", out var type) && type.GetString() == "v2.core.event";
    }
}
