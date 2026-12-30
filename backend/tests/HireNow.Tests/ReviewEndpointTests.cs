using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Tests;

public sealed class ReviewEndpointTests : IDisposable
{
    private readonly TestApi _api = new();
    private readonly object _input = new { stars = 5, comment = "Excellent work" };

    public void Dispose()
    {
        _api.Dispose();
    }

    private async Task<Order> CreateOrder(int daysAgo = 1, OrderStatus status = OrderStatus.Completed)
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller"));
        return _api.Query(db =>
        {
            var order = new Order
            {
                BuyerId = "buyer", SellerId = "seller", ListingId = listing.Id,
                Requirements = "Logo", Status = status
            };
            db.OrderStatusHistory.Add(new OrderStatusHistory
            {
                Order = order, Status = status, ChangedAt = DateTime.UtcNow.AddDays(-daysAgo), ChangedBy = "buyer"
            });
            db.SaveChanges();
            return order;
        });
    }

    [Fact]
    public async Task Only_participants_with_the_right_role_can_review_completed_orders()
    {
        var order = await CreateOrder();
        string path = $"/me/orders/{order.Id}/review";
        var buyer = _api.ClientFor("buyer", AccountRoles.Buyer);
        var other = _api.ClientFor("other", AccountRoles.Buyer);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().PostAsJsonAsync(path, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(path, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.ClientFor("buyer").PostAsJsonAsync(path, _input)).StatusCode);

        var active = await CreateOrder(status: OrderStatus.Delivered);
        string activePath = $"/me/orders/{active.Id}/review";
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync(activePath, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _api.ClientFor("seller").PostAsJsonAsync(activePath, _input)).StatusCode);

        var expired = await CreateOrder(31);
        string expiredPath = $"/me/orders/{expired.Id}/review";
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync(expiredPath, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.ClientFor("seller").PostAsJsonAsync(expiredPath, _input)).StatusCode);
    }

    [Fact]
    public async Task Service_review_has_one_submission_and_seven_days_to_edit()
    {
        var order = await CreateOrder(29);
        string path = $"/me/orders/{order.Id}/review";
        var buyer = _api.ClientFor("buyer", AccountRoles.Buyer);
        foreach (var invalid in new[] { (0, "Bad"), (6, "Great"), (4, " "), (4, new string('x', 1001)) })
        {
            var response = await buyer.PostAsJsonAsync(path, new { stars = invalid.Item1, comment = invalid.Item2 });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsJsonAsync(path, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync(path, _input)).StatusCode);
        var edit = new { stars = 3, comment = "Updated" };
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PutAsJsonAsync(path, edit)).StatusCode);
        var service = await _api.Anonymous().GetFromJsonAsync<JsonElement>($"/services/{order.ListingId}");
        Assert.Equal(3, service.GetProperty("averageRating").GetDouble());
        Assert.Equal("Updated", service.GetProperty("reviews")[0].GetProperty("comment").GetString());

        _api.Query(db =>
        {
            db.Reviews.Single().CreatedAt = DateTime.UtcNow.AddDays(-8);
            return db.SaveChanges();
        });
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PutAsJsonAsync(path, _input)).StatusCode);
    }

    [Fact]
    public async Task Public_reviews_show_names_and_dates_newest_first_and_update_search_cards()
    {
        Order order = await CreateOrder();
        _api.Query(db =>
        {
            db.Profiles.Add(new Profile { UserId = "buyer", DisplayName = "Sam" });
            db.Profiles.Add(new Profile { UserId = "second", DisplayName = "Alex" });
            var previousOrder = new Order
            {
                BuyerId = "second", SellerId = order.SellerId, ListingId = order.ListingId,
                Requirements = "Logo", Status = OrderStatus.Completed
            };
            db.Reviews.Add(new Review
            {
                Order = previousOrder, Stars = 2, Comment = "First", CreatedAt = DateTime.UtcNow.AddDays(-2)
            });
            return db.SaveChanges();
        });

        var buyer = _api.ClientFor("buyer", AccountRoles.Buyer);
        string path = $"/me/orders/{order.Id}";
        var before = await buyer.GetFromJsonAsync<JsonElement>(path);
        Assert.True(before.GetProperty("review").GetProperty("canCreate").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsJsonAsync($"{path}/review", _input)).StatusCode);
        var after = await buyer.GetFromJsonAsync<JsonElement>(path);
        Assert.False(after.GetProperty("review").GetProperty("canCreate").GetBoolean());
        Assert.True(after.GetProperty("review").GetProperty("canEdit").GetBoolean());

        var guest = _api.Anonymous();
        foreach (string url in new[] { $"/services/{order.ListingId}", "/sellers/seller" })
        {
            var page = await guest.GetFromJsonAsync<JsonElement>(url);
            var reviews = page.GetProperty("reviews");
            Assert.Equal("Sam", reviews[0].GetProperty("authorName").GetString());
            Assert.Equal("Alex", reviews[1].GetProperty("authorName").GetString());
            Assert.True(reviews[0].GetProperty("createdAt").GetDateTime() > reviews[1].GetProperty("createdAt").GetDateTime());
            Assert.Equal(3.5, page.GetProperty("averageRating").GetDouble());
            Assert.Equal(2, page.GetProperty("reviewCount").GetInt32());
        }

        var cards = await guest.GetFromJsonAsync<JsonElement[]>("/services");
        var card = cards!.Single(item => item.GetProperty("id").GetInt32() == order.ListingId);
        Assert.Equal(3.5, card.GetProperty("averageRating").GetDouble());
        Assert.Equal(2, card.GetProperty("reviewCount").GetInt32());
    }

    [Fact]
    public async Task Client_feedback_is_private_and_never_counts_towards_public_ratings()
    {
        var order = await CreateOrder();
        var buyer = _api.ClientFor("buyer", AccountRoles.Buyer);
        var seller = _api.ClientFor("seller");
        string path = $"/me/orders/{order.Id}/review";
        var feedback = new { stars = 2, comment = "Private feedback" };
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsJsonAsync(path, _input)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await seller.PostAsJsonAsync(path, feedback)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await seller.PostAsJsonAsync(path, feedback)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await seller.PutAsJsonAsync(path, feedback)).StatusCode);

        const string reviews = "/buyers/buyer/reviews";
        var guest = _api.Anonymous();
        var other = _api.ClientFor("other", AccountRoles.Buyer);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(reviews)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(reviews)).StatusCode);
        Assert.Contains("Private feedback", await buyer.GetStringAsync(reviews));
        Assert.Contains("Private feedback", await _api.ClientFor("another-seller").GetStringAsync(reviews));
        var requests = await seller.GetFromJsonAsync<JsonElement>("/seller/requests");
        Assert.Equal(2, requests[0].GetProperty("buyerRating").GetDouble());

        var profile = await guest.GetFromJsonAsync<JsonElement>("/sellers/seller");
        Assert.DoesNotContain("Private feedback", profile.ToString());
        Assert.Equal(1, profile.GetProperty("reviewCount").GetInt32());
        Assert.Equal(5, profile.GetProperty("averageRating").GetDouble());
        Assert.Equal(5, profile.GetProperty("services")[0].GetProperty("averageRating").GetDouble());
    }
}
