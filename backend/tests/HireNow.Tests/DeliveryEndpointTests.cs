using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HireNow.Application.Payments;
using HireNow.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace HireNow.Tests;

public class DeliveryEndpointTests : IDisposable
{
    private const string JobPath = "/jobs/auto-complete-orders";
    private const string JobKeyHeader = "X-Job-Key";

    private readonly TestApi _api = new();
    private readonly HttpClient _seller;
    private readonly HttpClient _buyer;

    public DeliveryEndpointTests()
    {
        _seller = _api.ClientFor("seller-1");
        _buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
    }

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_seller_delivers_with_a_file_and_the_buyer_downloads_it()
    {
        var orderId = await PaidOrder();

        var response = await Deliver(orderId, "Here are your logos.", file: ("logos.zip", [1, 2, 3]));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var detail = await Detail(_buyer, orderId);
        Assert.Equal("Delivered", detail.Order.Status);
        Assert.Equal("Held", detail.Payment);
        Assert.Equal("ApproveDelivery", detail.NextAction);
        Assert.Equal("Here are your logos.", detail.Delivery!.Message);
        Assert.Equal("logos.zip", detail.Delivery.FileName);
        Assert.Equal(3, detail.Delivery.FileSize);
        Assert.Equal(detail.Delivery.DeliveredAt.AddDays(3), detail.Delivery.AutoCompleteAt);
        Assert.Equal(DateTimeKind.Utc, detail.Delivery.DeliveredAt.Kind);

        var download = await _buyer.GetAsync($"/me/orders/{orderId}/delivery/file");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(new byte[] { 1, 2, 3 }, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);

        // Nobody outside the order can see the proof.
        Assert.Equal(HttpStatusCode.NotFound,
            (await _api.ClientFor("buyer-2", AccountRoles.Buyer).GetAsync($"/me/orders/{orderId}/delivery/file")).StatusCode);
    }

    [Fact]
    public async Task A_delivery_needs_a_message_and_a_file_or_a_valid_link()
    {
        var orderId = await PaidOrder();

        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(orderId, "Done")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(orderId, "", link: "https://drive.test/logos")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(orderId, "Done", link: "javascript:alert(1)")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Deliver(orderId, "Done", file: ("big.bin", new byte[OrderDelivery.MaxFileBytes + 1]))).StatusCode);
        Assert.Equal("Paid", (await Detail(_buyer, orderId)).Order.Status);

        Assert.Equal(HttpStatusCode.NoContent, (await Deliver(orderId, "Done", link: "https://drive.test/logos")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _buyer.GetAsync($"/me/orders/{orderId}/delivery/file")).StatusCode);
    }

    [Fact]
    public async Task Only_the_seller_can_deliver_and_only_a_paid_order()
    {
        var acceptedId = await AcceptedOrder();
        Assert.Equal(HttpStatusCode.Conflict, (await Deliver(acceptedId, "Done", link: "https://drive.test/x")).StatusCode);

        var orderId = await PaidOrder();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Deliver(orderId, "Done", link: "https://drive.test/x", client: _api.ClientFor("seller-2"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Deliver(orderId, "Done", link: "https://drive.test/x", client: _buyer)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Deliver(orderId, "Done", link: "https://drive.test/x")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Deliver(orderId, "Again", link: "https://drive.test/y")).StatusCode);
    }

    [Fact]
    public async Task Approving_completes_the_order_and_pays_the_seller_the_price_minus_the_fee()
    {
        var orderId = await DeliveredOrder();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _api.ClientFor("buyer-2", AccountRoles.Buyer).PostAsync($"/me/orders/{orderId}/approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _buyer.PostAsync($"/me/orders/{orderId}/approve", null)).StatusCode);

        var transfer = Assert.Single(_api.Payments.Transfers);
        Assert.Equal(13500, transfer.AmountMinor); // 150 lei minus 10%, in bani
        Assert.Equal("acct_seller-1", transfer.DestinationAccountId);
        Assert.Equal("pi_1", transfer.PaymentIntentId);

        var detail = await Detail(_seller, orderId);
        Assert.Equal("Completed", detail.Order.Status);
        Assert.Equal("Released", detail.Payment);
        Assert.Equal("buyer-1", detail.Timeline.Last().ChangedBy);

        Assert.Equal(HttpStatusCode.Conflict, (await _buyer.PostAsync($"/me/orders/{orderId}/approve", null)).StatusCode);
        Assert.Single(_api.Payments.Transfers);
    }

    [Fact]
    public async Task A_failed_transfer_shows_payout_pending_until_the_daily_job_retries_it()
    {
        var orderId = await DeliveredOrder();
        _api.Payments.FailTransfers = true;

        Assert.Equal(HttpStatusCode.NoContent, (await _buyer.PostAsync($"/me/orders/{orderId}/approve", null)).StatusCode);
        var detail = await Detail(_buyer, orderId);
        Assert.Equal("Completed", detail.Order.Status);
        Assert.Equal("PayoutPending", detail.Payment);

        Assert.Equal(new AutoCompleteDto(0, 0, 1), await RunJob());
        Assert.Equal("PayoutPending", (await Detail(_buyer, orderId)).Payment);

        _api.Payments.FailTransfers = false;
        Assert.Equal(new AutoCompleteDto(0, 1, 0), await RunJob());
        Assert.Equal("Released", (await Detail(_buyer, orderId)).Payment);
        Assert.Equal(new AutoCompleteDto(0, 0, 0), await RunJob());
        Assert.Single(_api.Payments.Transfers);
    }

    [Fact]
    public async Task The_daily_job_completes_orders_delivered_more_than_three_days_ago()
    {
        var oldId = await DeliveredOrder();
        var recentId = await DeliveredOrder(buyer: _api.ClientFor("buyer-2", AccountRoles.Buyer));
        Backdate(oldId, TimeSpan.FromDays(3) + TimeSpan.FromMinutes(1));
        Backdate(recentId, TimeSpan.FromDays(2));

        Assert.Equal(new AutoCompleteDto(1, 1, 0), await RunJob());

        var detail = await Detail(_buyer, oldId);
        Assert.Equal("Completed", detail.Order.Status);
        Assert.Equal("Released", detail.Payment);
        Assert.Equal("system", detail.Timeline.Last().ChangedBy);
        Assert.Equal("System", detail.Timeline.Last().ChangedByName);
        Assert.Equal("LeaveReview", detail.NextAction);
        Assert.Equal("Delivered", (await Detail(_seller, recentId)).Order.Status);
        Assert.Equal(oldId, Assert.Single(_api.Payments.Transfers).OrderId);
    }

    [Fact]
    public async Task The_daily_job_needs_the_shared_key()
    {
        var anonymous = _api.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(JobPath, null)).StatusCode);

        var wrong = new HttpRequestMessage(HttpMethod.Post, JobPath);
        wrong.Headers.Add(JobKeyHeader, "guess");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(wrong)).StatusCode);

        // A signed-in user is not the scheduler either.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.ClientFor("admin-1", AccountRoles.Admin).PostAsync(JobPath, null)).StatusCode);
    }

    private async Task<AutoCompleteDto> RunJob()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, JobPath);
        request.Headers.Add(JobKeyHeader, TestApi.JobKey);
        var response = await _api.Anonymous().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AutoCompleteDto>())!;
    }

    private void Backdate(int orderId, TimeSpan age) => _api.Query(db =>
    {
        db.OrderDeliveries.Single(delivery => delivery.OrderId == orderId).DeliveredAt = DateTime.UtcNow - age;
        return db.SaveChanges();
    });

    private Task<HttpResponseMessage> Deliver(int orderId, string message, string? link = null,
                                              (string Name, byte[] Content)? file = null, HttpClient? client = null)
    {
        var form = new MultipartFormDataContent { { new StringContent(message), "message" } };
        if (link is not null)
        {
            form.Add(new StringContent(link), "link");
        }

        if (file is { } proof)
        {
            var content = new ByteArrayContent(proof.Content);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            form.Add(content, "file", proof.Name);
        }

        return (client ?? _seller).PostAsync($"/seller/orders/{orderId}/deliver", form);
    }

    private async Task<int> DeliveredOrder(HttpClient? buyer = null)
    {
        var orderId = await PaidOrder(buyer);
        Assert.Equal(HttpStatusCode.NoContent, (await Deliver(orderId, "Done", link: "https://drive.test/logos")).StatusCode);
        return orderId;
    }

    // Accepted, then paid through Checkout as Stripe's webhook would report it.
    private async Task<int> PaidOrder(HttpClient? buyer = null)
    {
        var orderId = await AcceptedOrder(buyer);
        var outcome = await _api.WithScope(services => services.GetRequiredService<PaymentService>()
            .HandleAsync(new CheckoutPaid(orderId, $"cs_{orderId}", "pi_1"), default));
        Assert.Equal(WebhookOutcomeKind.Done, outcome.Kind);
        return orderId;
    }

    private async Task<int> AcceptedOrder(HttpClient? buyer = null)
    {
        if (_api.Query(db => !db.PayoutAccounts.Any()))
        {
            _api.ActivatePayouts("seller-1");
        }

        var listing = await ListingEndpointTests.Create(_seller);
        var created = await (buyer ?? _buyer).PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var orderId = (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;
        var accepted = await _seller.PostAsJsonAsync($"/seller/requests/{orderId}/accept",
            new { finalPrice = 150, deliveryDate = "2099-12-20" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        return orderId;
    }

    private static async Task<OrderDetailDto> Detail(HttpClient client, int orderId) =>
        (await client.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{orderId}"))!;

    private sealed record IdDto(int Id);
    private sealed record AutoCompleteDto(int Completed, int Paid, int PayoutsPending);
    private sealed record OrderDto(int Id, string Status);
    private sealed record TimelineDto(string Status, string ChangedBy, string ChangedByName);
    private sealed record DeliveryDto(string Message, string? Link, string? FileName, long? FileSize,
                                      DateTime DeliveredAt, DateTime AutoCompleteAt);
    private sealed record OrderDetailDto(OrderDto Order, TimelineDto[] Timeline, string? NextAction, string? Payment,
                                         DeliveryDto? Delivery);
}
