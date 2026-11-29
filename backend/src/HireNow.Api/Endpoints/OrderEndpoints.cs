using System.Security.Claims;
using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Api.Endpoints;

internal static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/services")
            .RequireAuthorization(AccountRoles.Buyer)
            .MapPost("/{listingId:int}/requests", CreateOrder);

        app.MapGroup("/me/requests")
            .RequireAuthorization(AccountRoles.Buyer)
            .MapGet("/", GetMyRequests);

        app.MapGroup("/me/orders")
            .RequireAuthorization(AccountRoles.Buyer)
            .MapPost("/{orderId:int}/withdraw", WithdrawOrder);
    }

    private static async Task<IResult> CreateOrder(int listingId, CreateOrderRequest request,
                                                   ClaimsPrincipal user, OrderService orders,
                                                   CancellationToken cancellationToken)
    {
        var outcome = await orders.CreateAsync(
            listingId,
            new CreateOrderInput(request.Message, request.Budget, request.PreferredDate),
            user.FindFirstValue("sub")!,
            cancellationToken);

        return outcome.Kind == OrderOutcomeKind.Success
            ? TypedResults.Created((string?)null, ToResponse(outcome.Order!, outcome.Listing))
            : ToResult(outcome);
    }

    private static async Task<IResult> GetMyRequests(ClaimsPrincipal user, OrderService orders,
                                                     CancellationToken cancellationToken)
    {
        var results = await orders.GetByBuyerAsync(user.FindFirstValue("sub")!, cancellationToken);
        var response = results.Select(order => ToResponse(order, order.Listing)).ToArray();
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> WithdrawOrder(int orderId, ClaimsPrincipal user,
                                                     OrderService orders, CancellationToken cancellationToken)
    {
        var outcome = await orders.WithdrawAsync(
            orderId,
            user.FindFirstValue("sub")!,
            cancellationToken);

        return outcome.Kind == OrderOutcomeKind.Success
            ? TypedResults.Ok(ToResponse(outcome.Order!, outcome.Listing))
            : ToResult(outcome);
    }

    private static IResult ToResult(OrderOutcome outcome)
    {
        return outcome.Kind switch
        {
            OrderOutcomeKind.NotFound => TypedResults.NotFound(),
            OrderOutcomeKind.Forbidden => TypedResults.Forbid(),
            OrderOutcomeKind.Validation => TypedResults.ValidationProblem(outcome.Errors!),
            OrderOutcomeKind.Conflict => TypedResults.Problem(title: "order-conflict",
                                                              detail: outcome.Detail,
                                                              statusCode: StatusCodes.Status409Conflict),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
        };
    }

    private static OrderResponse ToResponse(Order order, Listing? listing)
    {
        var status = order.Status == OrderStatus.Requested ? "Pending" : order.Status.ToString();
        return new OrderResponse(order.Id, order.ListingId, listing?.Title ?? string.Empty,
            order.Requirements, order.Budget, order.DesiredDeadline, status, order.CreatedAt);
    }
}

internal sealed record CreateOrderRequest(string? Message, decimal? Budget, DateTime? PreferredDate);

internal sealed record OrderResponse(
    int Id,
    int ServiceId,
    string ServiceTitle,
    string Message,
    decimal? Budget,
    DateTime? PreferredDate,
    string Status,
    DateTime CreatedAt);
