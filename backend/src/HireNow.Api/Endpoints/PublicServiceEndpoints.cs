using HireNow.Application.PublicServices;
using HireNow.Application.Reviews;
using HireNow.Application.Users;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

/// <summary>What anyone can see, signed in or not: seller profiles and Published services.</summary>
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
        ReviewService reviews,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var (profile, services) = await publicServices.GetSellerAsync(userId, cancellationToken);

        if (profile is null && services.Count == 0)
        {
            return TypedResults.NotFound();
        }

        ReviewItem[] feedback = await reviews.GetSellerReviewsAsync(userId, cancellationToken);
        var ratings = await reviews.GetServiceRatingsAsync(services.Select(service => service.Id).ToArray(), cancellationToken);
        var followerCount = await userFollows.GetFollowerCountAsync(userId, cancellationToken);
        return TypedResults.Ok(new SellerProfileResponse(
            userId,
            profile?.DisplayName is { Length: > 0 } name ? name : UnnamedSeller,
            profile?.Bio ?? string.Empty,
            profile?.Location ?? string.Empty,
            profile?.ProfilePhoto ?? string.Empty,
            followerCount,
            feedback.Average(review => (double?)review.Stars),
            feedback.Length,
            CompletedOrders: 0,
            services.Select(service => ToSummary(service, ratings.GetValueOrDefault(service.Id))).ToArray(),
            feedback));
    }

    private static async Task<IResult> GetService(int id, PublicServiceService publicServices, ReviewService reviews, CancellationToken cancellationToken)
    {
        var (listing, sellerName) = await publicServices.GetServiceAsync(id, cancellationToken);
        if (listing is null)
        {
            return TypedResults.NotFound();
        }

        ReviewItem[] feedback = await reviews.GetServiceReviewsAsync(id, cancellationToken);
        return TypedResults.Ok(new ServiceResponse(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.Category.Name,
            listing.MinimumPrice,
            listing.MaximumPrice,
            CoverImageUrl: null,
            feedback.Average(review => (double?)review.Stars),
            feedback.Length,
            new SellerSummary(listing.UserId, string.IsNullOrWhiteSpace(sellerName) ? UnnamedSeller : sellerName),
            feedback));
    }

    private static async Task<IResult> SearchServices(string? q, PublicServiceService publicServices, ReviewService reviews, CancellationToken cancellationToken)
    {
        var listings = await publicServices.SearchAsync(q, cancellationToken);
        var ratings = await reviews.GetServiceRatingsAsync(listings.Select(listing => listing.Id).ToArray(), cancellationToken);
        return TypedResults.Ok(listings.Select(listing => ToSummary(listing, ratings.GetValueOrDefault(listing.Id))).ToArray());
    }

    private static ServiceSummary ToSummary(Listing listing, Rating? rating) => new(
        listing.Id,
        listing.Title,
        listing.Category.Name,
        listing.MinimumPrice,
        listing.MaximumPrice,
        CoverImageUrl: null,
        rating?.Average,
        rating?.Count ?? 0);
}

/// <summary>A service as it appears on a card: on a seller's profile now, and in search results (HN-13).</summary>
internal sealed record ServiceSummary(int Id, string Title, string Category, long MinimumPrice, long MaximumPrice, string? CoverImageUrl, double? AverageRating, int ReviewCount);

internal sealed record SellerProfileResponse(
    string UserId, string DisplayName, string Bio, string Location, string ProfilePhoto, int FollowerCount,
    double? AverageRating, int ReviewCount, int CompletedOrders, ServiceSummary[] Services, ReviewItem[] Reviews);

internal sealed record SellerSummary(string UserId, string DisplayName);

internal sealed record ServiceResponse(
    int Id, string Title, string Description, string Category, long MinimumPrice, long MaximumPrice,
    string? CoverImageUrl, double? AverageRating, int ReviewCount, SellerSummary Seller, ReviewItem[] Reviews);
