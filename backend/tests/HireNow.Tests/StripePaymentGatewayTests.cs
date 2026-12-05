using System.Security.Cryptography;
using System.Text;
using HireNow.Application.Payments;
using HireNow.Infrastructure.Payments;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace HireNow.Tests;

/// <summary>Webhook parsing against payloads signed the way Stripe signs them. No network calls.</summary>
public class StripePaymentGatewayTests
{
    private const string Secret = "whsec_test_secret";

    private readonly StripePaymentGateway _gateway = new(new StripeClient("sk_test_unused"),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Stripe:WebhookSecret"] = Secret }).Build());

    [Theory]
    [InlineData("checkout.session.completed")]
    [InlineData("checkout.session.async_payment_succeeded")]
    public void A_paid_checkout_names_the_order(string type)
    {
        var payload = CheckoutEvent(type, "paid");

        Assert.True(_gateway.TryParseWebhook(payload, Sign(payload), out var paymentEvent));
        Assert.Equal(new CheckoutPaid(42, "cs_test_1", "pi_test_1"), paymentEvent);
    }

    [Fact]
    public void A_checkout_still_waiting_for_its_money_is_not_a_payment()
    {
        var payload = CheckoutEvent("checkout.session.completed", "unpaid");

        Assert.True(_gateway.TryParseWebhook(payload, Sign(payload), out var paymentEvent));
        Assert.Null(paymentEvent);
    }

    [Fact]
    public void Unsigned_forged_or_tampered_payloads_are_rejected()
    {
        var payload = CheckoutEvent("checkout.session.completed", "paid");

        Assert.False(_gateway.TryParseWebhook(payload, null, out _));
        Assert.False(_gateway.TryParseWebhook(payload, Sign(payload, "whsec_someone_else"), out _));
        Assert.False(_gateway.TryParseWebhook(payload.Replace("42", "43"), Sign(payload), out _));
        Assert.False(_gateway.TryParseWebhook("not json", Sign("not json"), out _));
    }

    [Fact]
    public void A_thin_recipient_capability_event_names_the_account()
    {
        var payload = """
            {"id":"evt_test_2","object":"v2.core.event",
             "type":"v2.core.account[configuration.recipient].capability_status_updated",
             "livemode":false,"created":"2026-12-05T10:00:00.000Z",
             "related_object":{"id":"acct_test_1","type":"v2.core.account","url":"/v2/core/accounts/acct_test_1"}}
            """;

        Assert.True(_gateway.TryParseWebhook(payload, Sign(payload), out var paymentEvent));
        Assert.Equal(new PayoutAccountChanged("acct_test_1"), paymentEvent);
    }

    [Fact]
    public void Thin_events_use_their_own_signing_secret_when_one_is_set()
    {
        var gateway = new StripePaymentGateway(new StripeClient("sk_test_unused"), new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Stripe:WebhookSecret"] = Secret,
                ["Stripe:ThinWebhookSecret"] = "whsec_thin_destination",
            }).Build());
        var thin = """
            {"id":"evt_test_3","object":"v2.core.event","type":"v2.core.account[configuration.recipient].capability_status_updated",
             "livemode":false,"created":"2026-12-05T10:00:00.000Z",
             "related_object":{"id":"acct_test_1","type":"v2.core.account","url":"/v2/core/accounts/acct_test_1"}}
            """;
        var snapshot = CheckoutEvent("checkout.session.completed", "paid");

        Assert.True(gateway.TryParseWebhook(thin, Sign(thin, "whsec_thin_destination"), out _));
        Assert.False(gateway.TryParseWebhook(thin, Sign(thin), out _));
        Assert.True(gateway.TryParseWebhook(snapshot, Sign(snapshot), out _));
    }

    [Fact]
    public void A_classic_account_update_names_the_account()
    {
        var payload = Event("account.updated", """{"id":"acct_test_1","object":"account"}""");

        Assert.True(_gateway.TryParseWebhook(payload, Sign(payload), out var paymentEvent));
        Assert.Equal(new PayoutAccountChanged("acct_test_1"), paymentEvent);
    }

    private static string CheckoutEvent(string type, string paymentStatus) => Event(type, $$$"""
        {"id":"cs_test_1","object":"checkout.session","status":"complete","payment_status":"{{{paymentStatus}}}",
         "payment_intent":"pi_test_1","metadata":{"orderId":"42"}}
        """);

    private static string Event(string type, string dataObject) => $$$"""
        {"id":"evt_test_1","object":"event","api_version":"2020-08-27","created":1764900000,"livemode":false,
         "pending_webhooks":1,"type":"{{{type}}}","data":{"object":{{{dataObject}}}}}
        """;

    private static string Sign(string payload, string secret = Secret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return $"t={timestamp},v1={Convert.ToHexStringLower(hash)}";
    }
}
