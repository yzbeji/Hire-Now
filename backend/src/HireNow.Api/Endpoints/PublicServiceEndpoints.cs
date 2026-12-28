using HireNow.Application.PublicServices;
using HireNow.Application.Users;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

/// <summary>What anyone can see, signed in or not: seller profiles and Published services.</summary>
/// <remarks>
/// Ratings (HN-28), completed orders (HN-22) and cover images (HN-08) don't exist yet.
/// Their fields are in the responses already, so the frontend and HN-13's search can rely on the shape.
/// </remarks>
internal static class PublicServiceEndpoints
{
    private const string UnnamedSeller = "Service provider";

    public static void MapPublicServiceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/sellers/{userId}", GetSeller)
            .WithSummary("Get a seller profile and their published services");
        app.MapGet("/services/{id:int}", GetService);
        app.MapGet("/services", SearchServices);
    }

    private static async Task<IResult> GetSeller(
        string userId,
        PublicServiceService publicServices,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var (profile, services) = await publicServices.GetSellerAsync(userId, cancellationToken);

        if (profile is null && services.Count == 0)
        {
            return TypedResults.NotFound();
        }

        var followerCount = await userFollows.GetFollowerCountAsync(userId, cancellationToken);
        return TypedResults.Ok(new SellerProfileResponse(
            userId,
            profile?.DisplayName is { Length: > 0 } name ? name : UnnamedSeller,
            profile?.Bio ?? string.Empty,
            profile?.Location ?? string.Empty,
            profile?.ProfilePhoto ?? string.Empty,
            followerCount,
            AverageRating: null,
            ReviewCount: 0,
            CompletedOrders: 0,
            services.Select(ToSummary).ToArray()));
    }

    private static async Task<IResult> GetService(int id, PublicServiceService publicServices, CancellationToken cancellationToken)
    {
        var (listing, sellerName) = await publicServices.GetServiceAsync(id, cancellationToken);
        if (listing is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new ServiceResponse(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.Category.Name,
            listing.MinimumPrice,
            listing.MaximumPrice,
            CoverImageUrl: null,
            AverageRating: null,
            ReviewCount: 0,
            new SellerSummary(listing.UserId, string.IsNullOrWhiteSpace(sellerName) ? UnnamedSeller : sellerName)));
    }

    private static async Task<IResult> SearchServices(string? q, PublicServiceService publicServices, CancellationToken cancellationToken)
    {
        var listings = await publicServices.SearchAsync(q, cancellationToken);
        return TypedResults.Ok(listings.Select(ToSummary).ToArray());
    }

    private static ServiceSummary ToSummary(Listing listing) => new(
        listing.Id,
        listing.Title,
        listing.Category.Name,
        listing.MinimumPrice,
        listing.MaximumPrice,
        CoverImageUrl: null,
        AverageRating: null,
        ReviewCount: 0);
}

/// <summary>A service as it appears on a card: on a seller's profile now, and in search results (HN-13).</summary>
internal sealed record ServiceSummary(int Id, string Title, string Category, long MinimumPrice, long MaximumPrice, string? CoverImageUrl, double? AverageRating, int ReviewCount);

internal sealed record SellerProfileResponse(
    string UserId, string DisplayName, string Bio, string Location, string ProfilePhoto, int FollowerCount,
    double? AverageRating, int ReviewCount, int CompletedOrders, ServiceSummary[] Services);

internal sealed record SellerSummary(string UserId, string DisplayName);

internal sealed record ServiceResponse(
    int Id, string Title, string Description, string Category, long MinimumPrice, long MaximumPrice,
    string? CoverImageUrl, double? AverageRating, int ReviewCount, SellerSummary Seller);
