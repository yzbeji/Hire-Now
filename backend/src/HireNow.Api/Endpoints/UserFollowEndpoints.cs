using System.Security.Claims;
using HireNow.Application.Reviews;
using HireNow.Application.Users;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

internal static class UserFollowEndpoints
{
    public static void MapUserFollowEndpoints(this IEndpointRouteBuilder app)
    {
        var following = app.MapGroup("/me/following")
            .RequireAuthorization(AccountRoles.Buyer);

        following.MapGet("/", GetFollowing)
            .WithName("GetMyFollowing")
            .WithSummary("List the sellers followed by the signed-in buyer")
            .Produces<FollowingSellerResponse[]>(StatusCodes.Status200OK);
        following.MapGet("/feed", GetFeed)
            .WithName("GetMyFollowingFeed")
            .WithSummary("List the newest published services from followed sellers")
            .Produces<FollowingFeedItemResponse[]>(StatusCodes.Status200OK);
        following.MapPost("/{sellerUserId}", Follow)
            .WithName("FollowSeller")
            .WithSummary("Follow a seller")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);
        following.MapDelete("/{sellerUserId}", Unfollow)
            .WithName("UnfollowSeller")
            .WithSummary("Unfollow a seller")
            .Produces(StatusCodes.Status204NoContent);

        app.MapGet("/sellers/{sellerUserId}/followers", GetFollowerCount)
            .WithName("GetSellerFollowers")
            .WithSummary("Count the buyers following a seller")
            .Produces<FollowerCountResponse>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> GetFollowing(
        ClaimsPrincipal user,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var userId = user.FindFirstValue("sub")!;
        var followedUserIds = await userFollows.GetFollowingUserIdsAsync(userId, cancellationToken);
        return TypedResults.Ok(followedUserIds.Select(followedUserId => new FollowingSellerResponse(followedUserId)).ToArray());
    }

    private static async Task<IResult> GetFeed(
        ClaimsPrincipal user,
        ReviewService reviews,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var userId = user.FindFirstValue("sub")!;
        var services = await userFollows.GetFollowingFeedAsync(userId, cancellationToken);
        int[] listingIds = services.Select(service => service.Id).ToArray();
        var ratings = await reviews.GetServiceRatingsAsync(listingIds, cancellationToken);
        return TypedResults.Ok(services.Select(service => new FollowingFeedItemResponse(
            service.Id,
            service.UserId,
            service.Title,
            service.Description,
            service.Category.Name,
            service.MinimumPrice,
            service.MaximumPrice,
            ratings.GetValueOrDefault(service.Id)?.Average,
            ratings.GetValueOrDefault(service.Id)?.Count ?? 0)).ToArray());
    }

    private static async Task<IResult> Follow(
        string sellerUserId,
        ClaimsPrincipal user,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var followerUserId = user.FindFirstValue("sub")!;
        if (followerUserId == sellerUserId)
        {
            return TypedResults.BadRequest();
        }

        var followed = await userFollows.FollowAsync(followerUserId, sellerUserId, cancellationToken);
        return followed ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<IResult> Unfollow(
        string sellerUserId,
        ClaimsPrincipal user,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        await userFollows.UnfollowAsync(user.FindFirstValue("sub")!, sellerUserId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetFollowerCount(
        string sellerUserId,
        UserFollowService userFollows,
        CancellationToken cancellationToken)
    {
        var count = await userFollows.GetFollowerCountAsync(sellerUserId, cancellationToken);
        return TypedResults.Ok(new FollowerCountResponse(count));
    }
}

/// <summary>A seller followed by the signed-in buyer.</summary>
internal sealed record FollowingSellerResponse(string UserId);

/// <summary>A published service in the signed-in buyer's following feed.</summary>
internal sealed record FollowingFeedItemResponse(
    int Id,
    string SellerUserId,
    string Title,
    string Description,
    string Category,
    long MinimumPrice,
    long MaximumPrice,
    double? AverageRating,
    int ReviewCount);

/// <summary>Number of buyers currently following a seller.</summary>
internal sealed record FollowerCountResponse(int Count);
