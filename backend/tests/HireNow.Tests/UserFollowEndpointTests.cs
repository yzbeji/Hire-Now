using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;
using static HireNow.Tests.ListingEndpointTests;

namespace HireNow.Tests;

public sealed class UserFollowEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Buyer_can_follow_and_unfollow_a_seller_idempotently()
    {
        var seller = _api.ClientFor("seller-1");
        await Create(seller);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsync("/me/following/seller-1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsync("/me/following/seller-1", null)).StatusCode);
        var following = await buyer.GetFromJsonAsync<FollowingSellerDto[]>("/me/following") ?? [];
        Assert.Equal("seller-1", Assert.Single(following).UserId);

        var profile = await _api.Anonymous().GetFromJsonAsync<SellerProfileDto>("/sellers/seller-1");
        Assert.Equal(1, profile!.FollowerCount);
        var followerCount = await _api.Anonymous().GetFromJsonAsync<FollowerCountDto>("/sellers/seller-1/followers");
        Assert.Equal(1, followerCount!.Count);

        Assert.Equal(HttpStatusCode.NoContent, (await buyer.DeleteAsync("/me/following/seller-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.DeleteAsync("/me/following/seller-1")).StatusCode);
        following = await buyer.GetFromJsonAsync<FollowingSellerDto[]>("/me/following") ?? [];
        Assert.Empty(following);
        followerCount = await _api.Anonymous().GetFromJsonAsync<FollowerCountDto>("/sellers/seller-1/followers");
        Assert.Equal(0, followerCount!.Count);
    }

    [Fact]
    public async Task Following_feed_contains_only_published_services_from_followed_sellers_newest_first()
    {
        var firstSeller = _api.ClientFor("seller-1");
        var firstListing = await Create(firstSeller);
        var draftListing = await Create(firstSeller, status: "Draft");
        var hiddenListing = await Create(firstSeller);
        await firstSeller.PostAsync($"/me/listings/{hiddenListing.Id}/unpublish", null);

        var secondSeller = _api.ClientFor("seller-2");
        var secondListing = await Create(secondSeller);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        await buyer.PostAsync("/me/following/seller-1", null);
        await buyer.PostAsync("/me/following/seller-2", null);

        var feed = await buyer.GetFromJsonAsync<FollowingFeedItemDto[]>("/me/following/feed") ?? [];

        Assert.Equal([secondListing.Id, firstListing.Id], feed!.Select(item => item.Id));
        Assert.DoesNotContain(feed, item => item.Id == draftListing.Id || item.Id == hiddenListing.Id);
    }

    [Fact]
    public async Task Only_buyers_can_follow_existing_sellers_and_cannot_follow_themselves()
    {
        var seller = _api.ClientFor("seller-1");
        await Create(seller);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync("/me/following/missing-seller", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsync("/me/following/buyer-1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.GetAsync("/me/following")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().GetAsync("/me/following")).StatusCode);
    }

    private sealed record FollowingSellerDto(string UserId);
    private sealed record FollowerCountDto(int Count);
    private sealed record FollowingFeedItemDto(int Id, string SellerUserId);
    private sealed record SellerProfileDto(
        string UserId,
        string DisplayName,
        string Bio,
        string Location,
        string ProfilePhoto,
        int FollowerCount,
        double? AverageRating,
        int ReviewCount,
        int CompletedOrders,
        object[] Services);
}
