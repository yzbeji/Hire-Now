using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;

namespace HireNow.Tests;

public class OrderEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

    public OrderEndpointTests() => _api.ActivatePayouts("seller-1");

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_buyer_can_request_a_published_service_and_withdraw_it()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new
        {
            message = "I need a logo and brand guide.",
            budget = 125.50m,
            preferredDate = "2026-12-20",
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;
        Assert.Equal("Pending", order.Status);
        Assert.Equal(listing.Id, order.ServiceId);
        Assert.Equal("Logo design", order.ServiceTitle);
        Assert.Equal(125.50m, order.Budget);
        Assert.Equal(new DateTime(2026, 12, 20), order.PreferredDate);

        var myRequests = await buyer.GetFromJsonAsync<OrderResponse[]>("/me/requests");
        Assert.Single(myRequests!);
        Assert.Equal(order, myRequests![0]);

        var withdrawn = await buyer.PostAsync($"/me/orders/{order.Id}/withdraw", null);

        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
        Assert.Equal("Cancelled", (await withdrawn.Content.ReadFromJsonAsync<OrderResponse>())!.Status);
    }

    [Fact]
    public async Task A_buyer_cannot_create_two_open_requests_for_the_same_service()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var request = new { message = "First request." };

        Assert.Equal(HttpStatusCode.Created,
            (await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", request)).StatusCode);
        var duplicate = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", request);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task A_buyer_can_request_the_same_service_again_after_withdrawing()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var request = new { message = "A new logo.", budget = (decimal?)null, preferredDate = (string?)null };

        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", request);
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/me/orders/{order.Id}/withdraw", null)).StatusCode);

        var next = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", request);
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
    }

    [Fact]
    public async Task A_seller_cannot_request_a_service()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));

        var response = await _api.ClientFor("seller-2").PostAsJsonAsync($"/services/{listing.Id}/requests", new
        {
            message = "This should not be allowed.",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Requirements_are_limited_to_2000_characters()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        var response = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new
        {
            message = new string('x', 2001),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblem>();
        Assert.Contains("message", problem!.Errors.Keys);
    }

    [Fact]
    public async Task A_buyer_cannot_withdraw_someone_elses_order()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var firstBuyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var secondBuyer = _api.ClientFor("buyer-2", AccountRoles.Buyer);
        var created = await firstBuyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new
        {
            message = "First buyer's request.",
        });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;

        var response = await secondBuyer.PostAsync($"/me/orders/{order.Id}/withdraw", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var otherRequests = await secondBuyer.GetFromJsonAsync<OrderResponse[]>("/me/requests");
        Assert.Empty(otherRequests!);
    }

    [Fact]
    public async Task Seller_can_accept_and_buyer_sees_agreed_details()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;

        var accepted = await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", new
        {
            finalPrice = 150,
            deliveryDate = "2099-12-20",
        });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var sellerOrder = (await accepted.Content.ReadFromJsonAsync<SellerRequestResponse>())!;
        Assert.Equal("Accepted", sellerOrder.Status);
        Assert.Equal("buyer-1", sellerOrder.BuyerId);

        var mine = (await buyer.GetFromJsonAsync<OrderResponse[]>("/me/requests"))!;
        Assert.Equal("Accepted", mine[0].Status);
        Assert.Equal(150, mine[0].FinalPrice);
        Assert.Equal(new DateOnly(2099, 12, 20), mine[0].DeliveryDate);
        Assert.Equal(HttpStatusCode.Conflict,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/decline", new { reason = "No" })).StatusCode);
    }

    [Fact]
    public async Task Seller_can_decline_and_buyer_sees_reason()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;

        var declined = await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/decline", new { reason = "  Unavailable  " });
        Assert.Equal(HttpStatusCode.OK, declined.StatusCode);
        var mine = (await buyer.GetFromJsonAsync<OrderResponse[]>("/me/requests"))!;
        Assert.Equal("Declined", mine[0].Status);
        Assert.Equal("Unavailable", mine[0].DeclineReason);
        Assert.Equal(HttpStatusCode.Conflict,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", new { finalPrice = 100, deliveryDate = "2099-12-20" })).StatusCode);
    }

    [Fact]
    public async Task Seller_request_list_filters_counts_and_excludes_other_sellers()
    {
        var seller = _api.ClientFor("seller-1");
        var otherSeller = _api.ClientFor("seller-2");
        var listing = await ListingEndpointTests.Create(seller);
        var otherListing = await ListingEndpointTests.Create(otherSeller);
        var first = await _api.ClientFor("buyer-1", AccountRoles.Buyer)
            .PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "First" });
        var firstOrder = (await first.Content.ReadFromJsonAsync<OrderResponse>())!;
        var second = await _api.ClientFor("buyer-2", AccountRoles.Buyer)
            .PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "Second" });
        var secondOrder = (await second.Content.ReadFromJsonAsync<OrderResponse>())!;
        await _api.ClientFor("buyer-1", AccountRoles.Buyer)
            .PostAsJsonAsync($"/services/{otherListing.Id}/requests", new { message = "Other seller" });
        await seller.PostAsJsonAsync($"/seller/requests/{firstOrder.Id}/decline", new { reason = (string?)null });

        var all = (await seller.GetFromJsonAsync<SellerRequestResponse[]>("/seller/requests"))!;
        Assert.Equal(new[] { secondOrder.Id, firstOrder.Id }, all.Select(item => item.Id));
        var requested = (await seller.GetFromJsonAsync<SellerRequestResponse[]>("/seller/requests?status=Requested"))!;
        Assert.Single(requested);
        Assert.Equal(secondOrder.Id, requested[0].Id);
        var count = (await seller.GetFromJsonAsync<RequestCountResponse>("/seller/requests/count"))!;
        Assert.Equal(1, count.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.GetAsync("/seller/requests?status=99")).StatusCode);
    }

    [Fact]
    public async Task Seller_decision_checks_price_date_ownership_and_roles()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;
        var valid = new { finalPrice = 100, deliveryDate = "2099-12-20" };

        Assert.Equal(HttpStatusCode.BadRequest,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", new { finalPrice = 201, deliveryDate = "2000-01-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _api.ClientFor("seller-2").PostAsJsonAsync($"/seller/requests/{order.Id}/accept", valid)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await buyer.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", valid)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.Anonymous().GetAsync("/seller/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await seller.PostAsJsonAsync("/seller/requests/999999/accept", valid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/decline", new { reason = new string('x', 2001) })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", valid)).StatusCode);
    }

    [Fact]
    public async Task Seller_cannot_accept_or_decline_a_withdrawn_request()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;
        await buyer.PostAsync($"/me/orders/{order.Id}/withdraw", null);

        Assert.Equal(HttpStatusCode.Conflict,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", new { finalPrice = 100, deliveryDate = "2099-12-20" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/decline", new { reason = (string?)null })).StatusCode);
    }

    [Fact]
    public async Task Competing_seller_decisions_cannot_both_succeed()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;

        var decisions = await Task.WhenAll(
            seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept", new { finalPrice = 100, deliveryDate = "2099-12-20" }),
            seller.PostAsJsonAsync($"/seller/requests/{order.Id}/decline", new { reason = (string?)null }));

        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Order_history_is_visible_to_both_parties_and_records_status_changes()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var created = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>())!;

        var sellerDetail = (await seller.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{order.Id}"))!;
        Assert.Equal("AcceptOrDecline", sellerDetail.NextAction);
        Assert.Equal(new[] { "Requested" }, sellerDetail.Timeline.Select(item => item.Status));
        Assert.Equal("buyer-1", sellerDetail.Timeline[0].ChangedBy);
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync($"/seller/requests/{order.Id}/accept",
            new { finalPrice = 150, deliveryDate = "2099-12-20" })).StatusCode);

        var buyerDetail = (await buyer.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{order.Id}"))!;
        Assert.Equal("Accepted", buyerDetail.Order.Status);
        Assert.Equal(150, buyerDetail.Order.FinalPrice);
        Assert.Equal("PayNow", buyerDetail.NextAction);
        Assert.True(buyerDetail.CanWithdraw);
        Assert.Equal("Buyer", buyerDetail.ViewerRole);
        Assert.Equal(new[] { "Requested", "Accepted" }, buyerDetail.Timeline.Select(item => item.Status));
        Assert.Equal("seller-1", buyerDetail.Timeline[1].ChangedBy);

        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/me/orders/{order.Id}/withdraw", null)).StatusCode);
        var cancelled = (await seller.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{order.Id}"))!;
        Assert.Equal(new[] { "Requested", "Accepted", "Cancelled" }, cancelled.Timeline.Select(item => item.Status));
        Assert.Equal("buyer-1", cancelled.Timeline[2].ChangedBy);
        Assert.Null(cancelled.NextAction);
        Assert.True(cancelled.Timeline[0].ChangedAt <= cancelled.Timeline[1].ChangedAt);
        Assert.True(cancelled.Timeline[1].ChangedAt <= cancelled.Timeline[2].ChangedAt);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _api.ClientFor("other", AccountRoles.Buyer).GetAsync($"/me/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().GetAsync("/me/orders")).StatusCode);
    }

    [Fact]
    public async Task History_filters_include_declined_as_cancelled_and_keep_orders_private()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);
        var first = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "First" });
        var firstOrder = (await first.Content.ReadFromJsonAsync<OrderResponse>())!;
        await seller.PostAsJsonAsync($"/seller/requests/{firstOrder.Id}/decline", new { reason = "Busy" });
        var second = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "Second" });
        var secondOrder = (await second.Content.ReadFromJsonAsync<OrderResponse>())!;

        var all = (await buyer.GetFromJsonAsync<OrderHistoryDto[]>("/me/orders"))!;
        Assert.Equal(new[] { secondOrder.Id, firstOrder.Id }, all.Select(item => item.Id));
        var active = (await seller.GetFromJsonAsync<OrderHistoryDto[]>("/me/orders?filter=Active"))!;
        Assert.Single(active);
        Assert.Equal(secondOrder.Id, active[0].Id);
        var cancelled = (await buyer.GetFromJsonAsync<OrderHistoryDto[]>("/me/orders?filter=Cancelled"))!;
        Assert.Single(cancelled);
        Assert.Equal("Declined", cancelled[0].Status);
        var declined = (await buyer.GetFromJsonAsync<OrderDetailDto>($"/me/orders/{firstOrder.Id}"))!;
        Assert.Equal(new[] { "Requested", "Declined" }, declined.Timeline.Select(item => item.Status));
        Assert.Empty((await buyer.GetFromJsonAsync<OrderHistoryDto[]>("/me/orders?filter=Completed"))!);
        Assert.Empty((await _api.ClientFor("other").GetFromJsonAsync<OrderHistoryDto[]>("/me/orders"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.GetAsync("/me/orders?filter=unknown")).StatusCode);
    }

    private sealed record OrderHistoryDto(int Id, string Status, long? FinalPrice);
    private sealed record StatusHistoryDto(string Status, DateTime ChangedAt, string ChangedBy);
    private sealed record OrderDetailDto(OrderHistoryDto Order, string? NextAction, StatusHistoryDto[] Timeline,
        bool CanWithdraw, string ViewerRole);

    private sealed record OrderResponse(
        int Id,
        int ServiceId,
        string ServiceTitle,
        string Message,
        decimal? Budget,
        DateTime? PreferredDate,
        string Status,
        DateTime CreatedAt,
        long? FinalPrice = null,
        DateOnly? DeliveryDate = null,
        string? DeclineReason = null);

    private sealed record SellerRequestResponse(int Id, string BuyerId, string Status);
    private sealed record RequestCountResponse(int Count);

    private sealed record ValidationProblem(Dictionary<string, string[]> Errors);
}
