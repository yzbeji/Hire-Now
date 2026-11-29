using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;

namespace HireNow.Tests;

public class OrderEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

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

    private sealed record OrderResponse(
        int Id,
        int ServiceId,
        string ServiceTitle,
        string Message,
        decimal? Budget,
        DateTime? PreferredDate,
        string Status,
        DateTime CreatedAt);

    private sealed record ValidationProblem(Dictionary<string, string[]> Errors);
}
