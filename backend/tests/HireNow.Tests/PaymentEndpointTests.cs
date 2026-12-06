using System.Net;
using System.Net.Http.Json;
using HireNow.Application.Payments;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace HireNow.Tests;

public class PaymentEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_seller_can_accept_requests_only_once_stripe_activates_their_payouts()
    {
        var seller = _api.ClientFor("seller-1", email: "seller@hirenow.test");
        var orderId = await RequestService(seller);
        Assert.Equal("NotConnected", await GetPayoutStatus(seller));
        Assert.Equal(HttpStatusCode.Conflict, (await Accept(seller, orderId)).StatusCode);

        var link = await seller.PostAsync("/me/payouts/onboarding-link", null);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        var url = (await link.Content.ReadFromJsonAsync<RedirectDto>())!.Url;
        Assert.Contains("acct_seller-1", url);
        Assert.Contains("return=http://frontend.test/seller/payouts?payouts=done", url);
        Assert.Equal("Pending", await GetPayoutStatus(seller));
        Assert.Equal(HttpStatusCode.Conflict, (await Accept(seller, orderId)).StatusCode);

        _api.Payments.ReadyAccounts.Add("acct_seller-1");
        Assert.Equal("Active", await GetPayoutStatus(seller));
        Assert.Equal(HttpStatusCode.OK, (await Accept(seller, orderId)).StatusCode);

        // Asking again resumes the same connected account.
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsync("/me/payouts/onboarding-link", null)).StatusCode);
        Assert.Equal(1, _api.Query(db => db.PayoutAccounts.Count()));
    }

    [Fact]
    public async Task The_account_webhook_keeps_the_payout_status_up_to_date()
    {
        var seller = _api.ClientFor("seller-1", email: "seller@hirenow.test");
        await seller.PostAsync("/me/payouts/onboarding-link", null);

        _api.Payments.ReadyAccounts.Add("acct_seller-1");
        Assert.Equal(HttpStatusCode.OK, (await SendWebhook(new PayoutAccountChanged("acct_seller-1"))).StatusCode);
        Assert.Equal(PayoutStatus.Active, _api.Query(db => db.PayoutAccounts.Single().Status));

        // Stripe can take payouts away again, for example when it needs more documents.
        _api.Payments.ReadyAccounts.Clear();
        Assert.Equal(HttpStatusCode.OK, (await SendWebhook(new PayoutAccountChanged("acct_seller-1"))).StatusCode);
        Assert.Equal(PayoutStatus.Pending, _api.Query(db => db.PayoutAccounts.Single().Status));
        Assert.Equal(HttpStatusCode.OK, (await SendWebhook(new PayoutAccountChanged("acct_unknown"))).StatusCode);
    }

    [Fact]
    public async Task Payout_setup_is_for_sellers_with_an_email_address()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _api.ClientFor("seller-1").PostAsync("/me/payouts/onboarding-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _api.ClientFor("buyer-1", AccountRoles.Buyer).GetAsync("/me/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().GetAsync("/me/payouts")).StatusCode);
    }

    [Fact]
    public async Task A_buyer_pays_an_accepted_order_and_the_webhook_marks_it_paid_once()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);

        var checkout = await buyer.PostAsync($"/me/orders/{orderId}/checkout", null);
        Assert.Equal(HttpStatusCode.OK, checkout.StatusCode);
        Assert.Equal("https://checkout.stripe.test/cs_1", (await checkout.Content.ReadFromJsonAsync<RedirectDto>())!.Url);
        var request = Assert.Single(_api.Payments.Checkouts);
        Assert.Equal(15000, request.AmountMinor);
        Assert.Equal($"http://frontend.test/orders/{orderId}?payment=success", request.SuccessUrl);
        Assert.Equal("Accepted", (await Detail(buyer, orderId)).Order.Status);

        Assert.Equal(HttpStatusCode.OK, (await SendWebhook(new CheckoutPaid(orderId, "cs_1", "pi_1"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendWebhook(new CheckoutPaid(orderId, "cs_1", "pi_1"))).StatusCode);

        var detail = await Detail(_api.ClientFor("seller-1"), orderId);
        Assert.Equal("Paid", detail.Order.Status);
        Assert.Equal(new[] { "Requested", "Accepted", "Paid" }, detail.Timeline.Select(item => item.Status));
        Assert.Equal("stripe", detail.Timeline[2].ChangedBy);
        Assert.Equal("pi_1", _api.Query(db => db.Orders.Single().StripePaymentIntentId));
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsync($"/me/orders/{orderId}/checkout", null)).StatusCode);
    }

    [Fact]
    public async Task Paying_again_closes_the_previous_checkout_and_is_refused_once_it_was_paid()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);

        await buyer.PostAsync($"/me/orders/{orderId}/checkout", null);
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/me/orders/{orderId}/checkout", null)).StatusCode);
        Assert.Equal(new[] { "cs_1" }, _api.Payments.ClosedSessions);

        // The buyer paid in the other tab, and the webhook hasn't arrived yet.
        _api.Payments.PaidSessions.Add("cs_2");
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsync($"/me/orders/{orderId}/checkout", null)).StatusCode);
        Assert.Equal(2, _api.Payments.Checkouts.Count);
    }

    [Fact]
    public async Task Only_the_buyer_can_pay_and_only_for_an_accepted_order()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var requestedId = await RequestService(_api.ClientFor("seller-1"), buyer);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsync($"/me/orders/{requestedId}/checkout", null)).StatusCode);

        var orderId = await AcceptedOrder(_api.ClientFor("buyer-2", AccountRoles.Buyer));
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.PostAsync($"/me/orders/{orderId}/checkout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _api.ClientFor("seller-1").PostAsync($"/me/orders/{orderId}/checkout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync("/me/orders/999999/checkout", null)).StatusCode);
        Assert.Empty(_api.Payments.Checkouts);
    }

    [Fact]
    public async Task A_webhook_without_a_valid_signature_changes_nothing()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendWebhook(new CheckoutPaid(orderId, "cs_1", "pi_1"), signature: "forged")).StatusCode);
        Assert.Equal("Accepted", (await Detail(buyer, orderId)).Order.Status);
    }

    [Fact]
    public async Task Withdrawing_closes_the_open_checkout_so_it_can_no_longer_be_paid()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);
        await buyer.PostAsync($"/me/orders/{orderId}/checkout", null);

        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/me/orders/{orderId}/withdraw", null)).StatusCode);
        Assert.Equal(new[] { "cs_1" }, _api.Payments.ClosedSessions);

        // Should Stripe still report a payment, the cancelled order is left alone and flagged for a refund.
        Assert.Equal(WebhookOutcomeKind.NeedsAttention, (await Handle(new CheckoutPaid(orderId, "cs_1", "pi_1"))).Kind);
        Assert.Equal("Cancelled", (await Detail(buyer, orderId)).Order.Status);
    }

    [Fact]
    public async Task A_buyer_cannot_withdraw_once_the_checkout_was_paid()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);
        await buyer.PostAsync($"/me/orders/{orderId}/checkout", null);
        _api.Payments.PaidSessions.Add("cs_1");

        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsync($"/me/orders/{orderId}/withdraw", null)).StatusCode);
        Assert.Equal("Accepted", (await Detail(buyer, orderId)).Order.Status);
    }

    [Fact]
    public async Task Simultaneous_checkouts_leave_exactly_one_payable_session()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => buyer.PostAsync($"/me/orders/{orderId}/checkout", null)));

        var open = _api.Payments.Checkouts.Select((_, index) => $"cs_{index + 1}").Except(_api.Payments.ClosedSessions);
        Assert.Equal(_api.Query(db => db.Orders.Single().StripeCheckoutSessionId), Assert.Single(open));
    }

    [Fact]
    public async Task A_replayed_payment_without_a_payment_intent_is_not_flagged()
    {
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var orderId = await AcceptedOrder(buyer);
        await buyer.PostAsync($"/me/orders/{orderId}/checkout", null);

        Assert.Equal(WebhookOutcomeKind.Done, (await Handle(new CheckoutPaid(orderId, "cs_1", null))).Kind);
        Assert.Equal(WebhookOutcomeKind.Done, (await Handle(new CheckoutPaid(orderId, "cs_1", null))).Kind);
    }

    [Fact]
    public async Task A_seller_cannot_agree_a_price_stripe_cannot_charge()
    {
        _api.ActivatePayouts("seller-1");
        var seller = _api.ClientFor("seller-1");
        var listing = await seller.PostAsJsonAsync("/me/listings", new
        {
            title = "Quick fix", description = "Tiny jobs.", category = "Home Repairs",
            minimumPrice = 1, maximumPrice = 5, status = "Published",
        });
        var listingId = (await listing.Content.ReadFromJsonAsync<IdDto>())!.Id;
        var created = await _api.ClientFor("buyer-1", AccountRoles.Buyer)
            .PostAsJsonAsync($"/services/{listingId}/requests", new { message = "A shelf" });
        var orderId = (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await seller.PostAsJsonAsync($"/seller/requests/{orderId}/accept",
            new { finalPrice = 1, deliveryDate = "2099-12-20" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync($"/seller/requests/{orderId}/accept",
            new { finalPrice = 2, deliveryDate = "2099-12-20" })).StatusCode);
    }

    private async Task<int> AcceptedOrder(HttpClient buyer)
    {
        var seller = _api.ClientFor("seller-1");
        if (_api.Query(db => !db.PayoutAccounts.Any()))
        {
            _api.ActivatePayouts("seller-1");
        }

        var orderId = await RequestService(seller, buyer);
        Assert.Equal(HttpStatusCode.OK, (await Accept(seller, orderId)).StatusCode);
        return orderId;
    }

    private async Task<int> RequestService(HttpClient seller, HttpClient? buyer = null)
    {
        var listing = await ListingEndpointTests.Create(seller);
        buyer ??= _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        return (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static Task<HttpResponseMessage> Accept(HttpClient seller, int orderId) =>
        seller.PostAsJsonAsync($"/seller/requests/{orderId}/accept", new { finalPrice = 150, deliveryDate = "2099-12-20" });

    private static async Task<string> GetPayoutStatus(HttpClient seller) =>
        (await seller.GetFromJsonAsync<PayoutStatusDto>("/me/payouts"))!.Status;

    private static async Task<OrderDetailDto> Detail(HttpClient client, int orderId) =>
        (await client.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{orderId}"))!;

    private Task<WebhookOutcome> Handle(PaymentEvent paymentEvent) =>
        _api.WithScope(services => services.GetRequiredService<PaymentService>().HandleAsync(paymentEvent, default));

    private Task<HttpResponseMessage> SendWebhook(PaymentEvent paymentEvent,
                                                  string signature = TestApi.FakePaymentGateway.ValidSignature)
    {
        _api.Payments.NextEvent = paymentEvent;
        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/stripe") { Content = new StringContent("{}") };
        request.Headers.Add("Stripe-Signature", signature);
        return _api.Anonymous().SendAsync(request);
    }

    private sealed record IdDto(int Id);
    private sealed record RedirectDto(string Url);
    private sealed record PayoutStatusDto(string Status);
    private sealed record OrderDto(int Id, string Status);
    private sealed record TimelineDto(string Status, string ChangedBy);
    private sealed record OrderDetailDto(OrderDto Order, TimelineDto[] Timeline);
}
