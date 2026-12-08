using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;

namespace HireNow.Tests;

public sealed class SavedListingEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Buyer_can_save_a_published_listing_idempotently_and_remove_it()
    {
        var seller = _api.ClientFor("seller-1", AccountRoles.Seller);
        var listing = await ListingEndpointTests.Create(seller);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsync($"/me/saved-listings/{listing.Id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PostAsync($"/me/saved-listings/{listing.Id}", null)).StatusCode);

        var saved = await buyer.GetFromJsonAsync<SavedListingDto[]>("/me/saved-listings");
        var item = Assert.Single(saved!);
        Assert.Equal(listing.Id, item.Id);
        Assert.True(item.IsAvailable);

        Assert.Equal(HttpStatusCode.NoContent, (await buyer.DeleteAsync($"/me/saved-listings/{listing.Id}")).StatusCode);
        var afterRemoval = await buyer.GetFromJsonAsync<SavedListingDto[]>("/me/saved-listings");
        Assert.Empty(afterRemoval!);
    }

    [Fact]
    public async Task Saved_unpublished_listings_are_marked_unavailable()
    {
        var seller = _api.ClientFor("seller-1", AccountRoles.Seller);
        var listing = await ListingEndpointTests.Create(seller);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        await buyer.PostAsync($"/me/saved-listings/{listing.Id}", null);
        await seller.PostAsync($"/me/listings/{listing.Id}/unpublish", null);

        var saved = await buyer.GetFromJsonAsync<SavedListingDto[]>("/me/saved-listings");

        Assert.False(Assert.Single(saved!).IsAvailable);
    }

    [Fact]
    public async Task Only_buyers_can_manage_saved_listings_and_only_published_services_can_be_saved()
    {
        var seller = _api.ClientFor("seller-1", AccountRoles.Seller);
        var draft = await ListingEndpointTests.Create(seller, status: "Draft");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);

        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync($"/me/saved-listings/{draft.Id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.GetAsync("/me/saved-listings")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().GetAsync("/me/saved-listings")).StatusCode);
    }

    private sealed record SavedListingDto(int Id, string Title, string Description, string Category, long MinimumPrice, long MaximumPrice, bool IsAvailable);
}
