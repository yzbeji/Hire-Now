using System.Security.Claims;
using HireNow.Application.Orders;
using HireNow.Application.Reviews;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

internal static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/me/orders/{orderId:int}/review", [HttpMethods.Post, HttpMethods.Put], SaveReview)
            .RequireAuthorization(policy => policy.RequireClaim("sub"));
        app.MapGet("/buyers/{buyerId}/reviews", GetClientReviews)
            .RequireAuthorization(policy => policy.RequireClaim("sub"));
    }

    private static async Task<IResult> SaveReview(int orderId, ReviewInput input, HttpRequest request,
        ClaimsPrincipal user, OrderService orders, ReviewService reviews, CancellationToken cancellationToken)
    {
        string userId = user.FindFirstValue("sub")!;
        Order? order = await orders.FindVisibleOrderAsync(orderId, userId, cancellationToken);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        // The order determines which side the caller can review, even for dual-role accounts.
        bool isClientReview = order.SellerId == userId;
        if (!user.IsInRole(isClientReview ? AccountRoles.Seller : AccountRoles.Buyer))
        {
            return TypedResults.Forbid();
        }

        var errors = new Dictionary<string, string[]>();
        if (input.Stars is < 1 or > 5)
        {
            errors["stars"] = ["Choose between 1 and 5 stars."];
        }
        if (string.IsNullOrWhiteSpace(input.Comment) || input.Comment.Length > 1000)
        {
            errors["comment"] = ["Write a comment of up to 1,000 characters."];
        }
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        bool isEdit = HttpMethods.IsPut(request.Method);
        var history = await orders.GetStatusHistoryAsync(orderId, cancellationToken);
        bool saved = await reviews.TrySaveAsync(order, isClientReview, isEdit, input, history, cancellationToken);
        if (!saved)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict,
                detail: "This order is no longer eligible for that review action.");
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetClientReviews(string buyerId, ClaimsPrincipal user,
        ReviewService reviews, HttpResponse response, CancellationToken cancellationToken)
    {
        if (user.FindFirstValue("sub") != buyerId && !user.IsInRole(AccountRoles.Seller))
        {
            return TypedResults.Forbid();
        }

        response.Headers.CacheControl = "private, no-store";
        return TypedResults.Ok(await reviews.GetClientReviewsAsync(buyerId, cancellationToken));
    }
}
