using System.Security.Claims;
using HireNow.Application.Admin;
using HireNow.Application.Tickets;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

/// <summary>Feedback and complaints (HN-32): "My tickets" for every signed-in user, and the admin inbox.</summary>
internal static class TicketEndpoints
{
    // Users see the team's answers, not which admin wrote them.
    private const string SupportName = "HireNow support";

    public static void MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/me/tickets").RequireAuthorization(policy => policy.RequireClaim("sub"));
        mine.MapPost("/", CreateTicket);
        mine.MapGet("/", GetMyTickets);
        mine.MapGet("/{id:int}", GetMyTicket);

        var inbox = app.MapGroup("/admin/tickets").RequireAuthorization(AccountRoles.Admin);
        inbox.MapGet("/", GetInbox);
        inbox.MapGet("/{id:int}", GetTicket);
        inbox.MapPost("/{id:int}/replies", Reply);
        inbox.MapPost("/{id:int}/status", ChangeStatus);
    }

    private static async Task<IResult> CreateTicket(CreateTicketRequest request, ClaimsPrincipal user, TicketService tickets,
                                                    CancellationToken cancellationToken)
    {
        var outcome = await tickets.CreateAsync(user.FindFirstValue("sub")!,
            new TicketInput(request.Type, request.Subject, request.Description, request.OrderId, request.ReportedUserId), cancellationToken);
        return outcome.Kind == AdminOutcomeKind.Success
            ? TypedResults.Created($"/me/tickets/{outcome.Ticket!.Id}", ToMine(outcome.Ticket))
            : ToProblem(outcome);
    }

    private static async Task<IResult> GetMyTickets(ClaimsPrincipal user, TicketService tickets, CancellationToken cancellationToken) =>
        TypedResults.Ok((await tickets.GetMineAsync(user.FindFirstValue("sub")!, cancellationToken)).Select(ToMine).ToArray());

    private static async Task<IResult> GetMyTicket(int id, ClaimsPrincipal user, TicketService tickets, CancellationToken cancellationToken) =>
        await tickets.GetMineAsync(id, user.FindFirstValue("sub")!, cancellationToken) is { } ticket
            ? TypedResults.Ok(ToMine(ticket))
            : TypedResults.NotFound();

    private static async Task<IResult> GetInbox(string? status, string? type, int? page, int? pageSize, TicketService tickets,
                                                CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var statusFilter = TicketService.ParseStatus(status);
        if (!string.IsNullOrWhiteSpace(status) && statusFilter is null)
        {
            errors["status"] = ["Choose Open, InReview or Resolved."];
        }

        var typeFilter = TicketService.ParseType(type);
        if (!string.IsNullOrWhiteSpace(type) && typeFilter is null)
        {
            errors["type"] = ["Choose Feedback or Complaint."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var inbox = await tickets.GetInboxAsync(statusFilter, typeFilter, page, pageSize, cancellationToken);
        return TypedResults.Ok(new Paged<TicketSummaryResponse>(
            inbox.Items.Select(item => ToSummary(item.Ticket, item.AuthorName)).ToArray(), inbox.Total, inbox.Page, inbox.PageSize));
    }

    private static async Task<IResult> GetTicket(int id, TicketService tickets, CancellationToken cancellationToken)
    {
        var view = await tickets.GetForAdminAsync(id, cancellationToken);
        if (view is null)
        {
            return TypedResults.NotFound();
        }

        var ticket = view.Ticket;
        var order = view.Order;
        return TypedResults.Ok(new AdminTicketResponse(
            ToSummary(ticket, view.AuthorName),
            ticket.Description,
            ticket.ReportedUserId,
            ticket.ReportedUserId is null ? null : view.Names.GetValueOrDefault(ticket.ReportedUserId) ?? TicketService.UnnamedUser,
            ticket.Replies.Select(reply => new TicketReplyResponse(reply.Id, reply.AuthorName, reply.Message, AsUtc(reply.CreatedAt))).ToArray(),
            order is null
                ? null
                : new TicketOrderResponse(
                    order.Id,
                    order.Listing?.Title ?? "Service",
                    order.BuyerId,
                    view.Names.GetValueOrDefault(order.BuyerId) ?? "Buyer",
                    order.SellerId,
                    view.Names.GetValueOrDefault(order.SellerId) ?? "Service provider",
                    order.Status.ToString(),
                    order.FinalPrice,
                    AsUtc(order.CreatedAt),
                    OrderTimelines.Build(order, view.OrderTimeline, view.Names))));
    }

    private static async Task<IResult> Reply(int id, ReplyRequest request, ClaimsPrincipal user, TicketService tickets,
                                             CancellationToken cancellationToken)
    {
        var outcome = await tickets.ReplyAsync(id, request.Message, ActorOf(user), cancellationToken);
        return outcome.Kind == AdminOutcomeKind.Success ? TypedResults.NoContent() : ToProblem(outcome);
    }

    private static async Task<IResult> ChangeStatus(int id, ChangeStatusRequest request, ClaimsPrincipal user, TicketService tickets,
                                                    CancellationToken cancellationToken)
    {
        var outcome = await tickets.ChangeStatusAsync(id, request.Status, ActorOf(user), cancellationToken);
        return outcome.Kind == AdminOutcomeKind.Success ? TypedResults.NoContent() : ToProblem(outcome);
    }

    private static AdminActor ActorOf(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue("sub")!;
        return new(id, user.FindFirstValue("name") ?? user.FindFirstValue("preferred_username") ?? id);
    }

    private static IResult ToProblem(TicketOutcome outcome) => outcome.Kind switch
    {
        AdminOutcomeKind.NotFound => TypedResults.NotFound(),
        AdminOutcomeKind.Validation => TypedResults.ValidationProblem(outcome.Errors!),
        AdminOutcomeKind.Conflict => TypedResults.Problem(detail: outcome.Detail, statusCode: StatusCodes.Status409Conflict),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    private static MyTicketResponse ToMine(SupportTicket ticket) => new(
        ticket.Id,
        ticket.Type.ToString(),
        ticket.Status.ToString(),
        ticket.Subject,
        ticket.Description,
        ticket.OrderId,
        ticket.ReportedUserId,
        AsUtc(ticket.CreatedAt),
        AsUtc(ticket.UpdatedAt),
        ticket.Replies.Select(reply => new TicketReplyResponse(reply.Id, SupportName, reply.Message, AsUtc(reply.CreatedAt))).ToArray());

    private static TicketSummaryResponse ToSummary(SupportTicket ticket, string authorName) => new(
        ticket.Id,
        ticket.Type.ToString(),
        ticket.Status.ToString(),
        ticket.Subject,
        ticket.UserId,
        authorName,
        ticket.OrderId,
        AsUtc(ticket.CreatedAt),
        AsUtc(ticket.UpdatedAt));

    // SQL Server doesn't keep the time zone, so mark the stored UTC time as UTC and browsers show it in local time.
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

internal sealed record CreateTicketRequest(string? Type, string? Subject, string? Description, int? OrderId, string? ReportedUserId);
internal sealed record ReplyRequest(string? Message);
internal sealed record ChangeStatusRequest(string? Status);

internal sealed record TicketReplyResponse(int Id, string Author, string Message, DateTime CreatedAt);

internal sealed record MyTicketResponse(
    int Id, string Type, string Status, string Subject, string Description, int? OrderId, string? ReportedUserId,
    DateTime CreatedAt, DateTime UpdatedAt, TicketReplyResponse[] Replies);

internal sealed record TicketSummaryResponse(
    int Id, string Type, string Status, string Subject, string AuthorId, string AuthorName, int? OrderId,
    DateTime CreatedAt, DateTime UpdatedAt);

internal sealed record TicketOrderResponse(
    int Id, string ServiceTitle, string BuyerId, string BuyerName, string SellerId, string SellerName, string Status,
    long? FinalPrice, DateTime CreatedAt, StatusHistoryResponse[] Timeline);

internal sealed record AdminTicketResponse(
    TicketSummaryResponse Ticket, string Description, string? ReportedUserId, string? ReportedUserName,
    TicketReplyResponse[] Replies, TicketOrderResponse? Order);
