using System.Security.Claims;
using HireNow.Application.Orders;
using HireNow.Application.Reviews;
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

        var orderHistory = app.MapGroup("/me/orders")
            .RequireAuthorization(policy => policy.RequireClaim("sub"));
        orderHistory.MapGet("/", GetOrderHistory);
        orderHistory.MapGet("/{orderId:int}", GetOrderDetail);

        var sellerRequests = app.MapGroup("/seller/requests")
            .RequireAuthorization(AccountRoles.Seller);
        sellerRequests.MapGet("/", GetSellerRequests);
        sellerRequests.MapGet("/count", GetSellerRequestCount);
        sellerRequests.MapPost("/{orderId:int}/accept", AcceptOrder);
        sellerRequests.MapPost("/{orderId:int}/decline", DeclineOrder);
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

    private static async Task<IResult> GetOrderHistory(string? filter, ClaimsPrincipal user, OrderService orders,
                                                       CancellationToken cancellationToken)
    {
        var normalized = filter?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalized) && normalized is not "active" and not "completed" and not "cancelled")
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["filter"] = ["Choose Active, Completed, or Cancelled."],
            });
        }

        var items = await orders.GetHistoryOrdersAsync(user.FindFirstValue("sub")!, normalized, cancellationToken);
        var userIds = items.SelectMany(order => new[] { order.BuyerId, order.SellerId }).Distinct().ToArray();
        var names = await orders.GetDisplayNamesAsync(userIds, cancellationToken);
        return TypedResults.Ok(items.Select(order => ToHistorySummary(order, names)).ToArray());
    }

    private static async Task<IResult> GetOrderDetail(int orderId, ClaimsPrincipal user, OrderService orders, ReviewService reviews,
                                                  CancellationToken cancellationToken)
    {
        var userId = user.FindFirstValue("sub")!;
        var order = await orders.FindVisibleOrderAsync(orderId, userId, cancellationToken);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        var names = await orders.GetDisplayNamesAsync([order.BuyerId, order.SellerId], cancellationToken);
        var history = await orders.GetStatusHistoryAsync(order.Id, cancellationToken);

        var timeline = OrderTimelines.Build(order, history, names);

        var delivery = await orders.GetDeliveryAsync(order.Id, cancellationToken);
        var deliveryResponse = delivery is null
            ? null
            : new DeliveryResponse(delivery.Message, delivery.Link, delivery.FileName, delivery.FileSize,
                AsUtc(delivery.DeliveredAt), AsUtc(delivery.DeliveredAt + DeliveryService.AutoCompleteAfter));

        bool isSeller = order.SellerId == userId;
        OrderReview? review = null;
        if (order.Status == OrderStatus.Completed && user.IsInRole(isSeller ? AccountRoles.Seller : AccountRoles.Buyer))
        {
            review = await reviews.GetStateAsync(order, isSeller, history, cancellationToken);
        }

        return TypedResults.Ok(new OrderDetailResponse(
            ToHistorySummary(order, names),
            order.Requirements,
            order.DesiredDeadline,
            order.DeliveryDate,
            order.DeclineReason,
            OrderNextActions.For(order, userId, review?.CanCreate == true),
            OrderNextActions.CanWithdraw(order, userId),
            isSeller ? "Seller" : "Buyer",
            timeline,
            ToPayment(order),
            deliveryResponse,
            review));
    }

    // SQL Server doesn't keep the time zone, so mark the stored UTC time as UTC and browsers show it in local time.
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Where the buyer's money is: held by HireNow, waiting to reach the seller, or sent.</summary>
    private static string? ToPayment(Order order) => order.Status switch
    {
        OrderStatus.Paid or OrderStatus.Delivered => "Held",
        OrderStatus.Completed => order.StripeTransferId is null ? "PayoutPending" : "Released",
        _ => null,
    };

    private static OrderHistorySummary ToHistorySummary(Order order, IReadOnlyDictionary<string, string> names)
    {
        var buyerName = names.GetValueOrDefault(order.BuyerId);
        var sellerName = names.GetValueOrDefault(order.SellerId);
        return new OrderHistorySummary(order.Id, order.ListingId, order.Listing?.Title ?? string.Empty,
            order.BuyerId, string.IsNullOrWhiteSpace(buyerName) ? "Buyer" : buyerName,
            order.SellerId, string.IsNullOrWhiteSpace(sellerName) ? "Service provider" : sellerName,
            order.FinalPrice, order.CreatedAt, order.Status.ToString());
    }

    private static async Task<IResult> GetSellerRequests(string? status, ClaimsPrincipal user, OrderService orders, ReviewService reviews,
                                                        CancellationToken cancellationToken)
    {
        OrderStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            var name = Enum.GetNames<OrderStatus>().FirstOrDefault(value =>
                string.Equals(value, status, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = ["Choose a valid order status."],
                });
            }

            filter = Enum.Parse<OrderStatus>(name);
        }

        var sellerId = user.FindFirstValue("sub")!;
        var results = await orders.GetBySellerAsync(sellerId, filter, cancellationToken);
        string[] buyerIds = results.Select(order => order.BuyerId).Distinct().ToArray();
        var names = await orders.GetDisplayNamesAsync(buyerIds, cancellationToken);
        var ratings = await reviews.GetClientRatingsAsync(buyerIds, cancellationToken);
        return TypedResults.Ok(results.Select(order => ToSellerResponse(order, names, ratings)).ToArray());
    }

    private static async Task<IResult> GetSellerRequestCount(ClaimsPrincipal user, OrderService orders,
                                                            CancellationToken cancellationToken)
    {
        var count = await orders.CountRequestedAsync(user.FindFirstValue("sub")!, cancellationToken);
        return TypedResults.Ok(new RequestCountResponse(count));
    }

    private static async Task<IResult> AcceptOrder(int orderId, AcceptOrderRequest request, ClaimsPrincipal user,
                                                   OrderService orders, CancellationToken cancellationToken)
    {
        var outcome = await orders.AcceptAsync(orderId, user.FindFirstValue("sub")!,
            new AcceptOrderInput(request.FinalPrice, request.DeliveryDate), cancellationToken);
        if (outcome.Kind != OrderOutcomeKind.Success)
        {
            return ToResult(outcome);
        }

        return TypedResults.Ok(ToSellerResponse(outcome.Order!));
    }

    private static async Task<IResult> DeclineOrder(int orderId, DeclineOrderRequest? request, ClaimsPrincipal user,
                                                    OrderService orders, CancellationToken cancellationToken)
    {
        var outcome = await orders.DeclineAsync(orderId, user.FindFirstValue("sub")!, request?.Reason, cancellationToken);
        if (outcome.Kind != OrderOutcomeKind.Success)
        {
            return ToResult(outcome);
        }

        return TypedResults.Ok(ToSellerResponse(outcome.Order!));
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
            order.Requirements, order.Budget, order.DesiredDeadline, status, order.CreatedAt,
            order.FinalPrice, order.DeliveryDate, order.DeclineReason);
    }

    private static SellerRequestResponse ToSellerResponse(Order order,
        IReadOnlyDictionary<string, string>? names = null, IReadOnlyDictionary<string, double>? ratings = null)
    {
        string? buyerName = names?.GetValueOrDefault(order.BuyerId);
        double? average = ratings != null && ratings.TryGetValue(order.BuyerId, out double rating) ? rating : null;
        return new SellerRequestResponse(order.Id, order.ListingId, order.Listing?.Title ?? string.Empty,
            order.BuyerId, string.IsNullOrWhiteSpace(buyerName) ? "Buyer" : buyerName,
            order.Requirements, order.Budget, order.DesiredDeadline,
            order.Status.ToString(), order.CreatedAt, order.FinalPrice, order.DeliveryDate, order.DeclineReason,
            order.Listing?.MinimumPrice ?? 0, order.Listing?.MaximumPrice ?? 0, average);
    }
}

internal sealed record CreateOrderRequest(string? Message, decimal? Budget, DateTime? PreferredDate);
internal sealed record AcceptOrderRequest(long? FinalPrice, DateOnly? DeliveryDate);
internal sealed record DeclineOrderRequest(string? Reason);
internal sealed record RequestCountResponse(int Count);
internal sealed record OrderHistorySummary(int Id, int ServiceId, string ServiceTitle, string BuyerId,
    string BuyerName, string SellerId, string SellerName, long? FinalPrice, DateTime CreatedAt, string Status);
internal sealed record StatusHistoryResponse(string Status, DateTime ChangedAt, string ChangedBy, string ChangedByName);
internal sealed record OrderDetailResponse(OrderHistorySummary Order, string Requirements, DateTime? DesiredDeadline,
    DateOnly? DeliveryDate, string? DeclineReason, string? NextAction, bool CanWithdraw, string ViewerRole,
    StatusHistoryResponse[] Timeline,
    string? Payment, DeliveryResponse? Delivery, OrderReview? Review);
internal sealed record DeliveryResponse(string Message, string? Link, string? FileName, long? FileSize,
    DateTime DeliveredAt, DateTime AutoCompleteAt);

internal sealed record SellerRequestResponse(int Id, int ServiceId, string ServiceTitle, string BuyerId,
    string BuyerName, string Message, decimal? Budget, DateTime? PreferredDate, string Status, DateTime CreatedAt,
    long? FinalPrice, DateOnly? DeliveryDate, string? DeclineReason,
    long MinimumPrice, long MaximumPrice, double? BuyerRating);

internal sealed record OrderResponse(
    int Id,
    int ServiceId,
    string ServiceTitle,
    string Message,
    decimal? Budget,
    DateTime? PreferredDate,
    string Status,
    DateTime CreatedAt,
    long? FinalPrice,
    DateOnly? DeliveryDate,
    string? DeclineReason);
