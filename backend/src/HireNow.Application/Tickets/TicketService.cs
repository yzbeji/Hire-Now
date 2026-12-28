using HireNow.Application.Admin;
using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Tickets;

public sealed record TicketInput(string? Type, string? Subject, string? Description, int? OrderId, string? ReportedUserId);

public sealed record TicketOutcome(AdminOutcomeKind Kind, SupportTicket? Ticket = null, string? Detail = null,
                                   Dictionary<string, string[]>? Errors = null);

/// <summary>A ticket as the admin sees it, with who sent it and, for an order, that order's timeline.</summary>
public sealed record AdminTicketView(
    SupportTicket Ticket,
    string AuthorName,
    Order? Order,
    IReadOnlyList<OrderStatusHistory> OrderTimeline,
    IReadOnlyDictionary<string, string> Names);

/// <summary>Feedback and complaints (HN-32): users send them, admins answer them in an inbox.</summary>
public sealed class TicketService(ITicketData data, IAdminData admin, IOrderData orders)
{
    private const int MaxUserIdLength = 450;

    // Shown when a user hasn't filled in their profile yet.
    public const string UnnamedUser = "User";

    public async Task<TicketOutcome> CreateAsync(string userId, TicketInput input, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        var type = ParseType(input.Type);
        if (type is null)
        {
            errors["type"] = ["Choose Feedback or Complaint."];
        }

        var subject = input.Subject?.Trim() ?? string.Empty;
        if (subject.Length == 0)
        {
            errors["subject"] = ["Add a subject."];
        }
        else if (subject.Length > SupportTicket.MaxSubjectLength)
        {
            errors["subject"] = [$"The subject must be {SupportTicket.MaxSubjectLength} characters or fewer."];
        }

        var description = input.Description?.Trim() ?? string.Empty;
        if (description.Length == 0)
        {
            errors["description"] = ["Describe what happened."];
        }
        else if (description.Length > SupportTicket.MaxDescriptionLength)
        {
            errors["description"] = [$"The description must be {SupportTicket.MaxDescriptionLength} characters or fewer."];
        }

        if (input.OrderId is { } orderId)
        {
            // The same answer whether the order doesn't exist or isn't theirs, so ids can't be probed.
            var order = await orders.FindAsync(orderId, cancellationToken);
            if (order is null || (order.BuyerId != userId && order.SellerId != userId))
            {
                errors["orderId"] = ["Choose one of your own orders."];
            }
        }

        var reportedUserId = string.IsNullOrWhiteSpace(input.ReportedUserId) ? null : input.ReportedUserId.Trim();
        if (reportedUserId == userId)
        {
            errors["reportedUserId"] = ["You can't report yourself."];
        }
        else if (reportedUserId is { Length: > MaxUserIdLength })
        {
            errors["reportedUserId"] = ["Choose a valid user."];
        }

        if (errors.Count > 0)
        {
            return new(AdminOutcomeKind.Validation, Errors: errors);
        }

        var now = DateTime.UtcNow;
        var ticket = new SupportTicket
        {
            UserId = userId,
            Type = type!.Value,
            Subject = subject,
            Description = description,
            OrderId = input.OrderId,
            ReportedUserId = reportedUserId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        data.Add(ticket);
        await data.SaveChangesAsync(cancellationToken);
        return new(AdminOutcomeKind.Success, ticket);
    }

    public Task<IReadOnlyList<SupportTicket>> GetMineAsync(string userId, CancellationToken cancellationToken) =>
        data.GetByUserAsync(userId, cancellationToken);

    /// <summary>The user's own ticket, or null, also when it is someone else's.</summary>
    public async Task<SupportTicket?> GetMineAsync(int id, string userId, CancellationToken cancellationToken)
    {
        var ticket = await data.FindAsync(id, cancellationToken);
        return ticket?.UserId == userId ? ticket : null;
    }

    public async Task<Paged<(SupportTicket Ticket, string AuthorName)>> GetInboxAsync(
        TicketStatus? status, TicketType? type, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var number = Math.Max(page ?? 1, 1);
        var size = Math.Clamp(pageSize ?? AdminService.DefaultPageSize, 1, AdminService.MaxPageSize);
        var (tickets, total) = await data.SearchAsync(status, type, (number - 1) * size, size, cancellationToken);
        var names = await admin.GetDisplayNamesAsync(tickets.Select(ticket => ticket.UserId).Distinct(), cancellationToken);

        return new(
            tickets.Select(ticket => (ticket, names.GetValueOrDefault(ticket.UserId) ?? UnnamedUser)).ToArray(),
            total, number, size);
    }

    public async Task<AdminTicketView?> GetForAdminAsync(int id, CancellationToken cancellationToken)
    {
        var ticket = await data.FindAsync(id, cancellationToken);
        if (ticket is null)
        {
            return null;
        }

        Order? order = null;
        IReadOnlyList<OrderStatusHistory> timeline = [];
        if (ticket.OrderId is { } orderId)
        {
            order = await orders.FindAsync(orderId, cancellationToken);
            timeline = order is null ? [] : await orders.GetStatusHistoryAsync(orderId, cancellationToken);
        }

        var ids = new[] { ticket.UserId, ticket.ReportedUserId, order?.BuyerId, order?.SellerId }
            .Concat(timeline.Select(item => item.ChangedBy))
            .OfType<string>()
            .Distinct()
            .ToArray();
        var names = await admin.GetDisplayNamesAsync(ids, cancellationToken);

        return new(ticket, names.GetValueOrDefault(ticket.UserId) ?? UnnamedUser, order, timeline, names);
    }

    public async Task<TicketOutcome> ReplyAsync(int id, string? message, AdminActor actor, CancellationToken cancellationToken)
    {
        var text = message?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > TicketReply.MaxMessageLength)
        {
            return new(AdminOutcomeKind.Validation, Errors: new()
            {
                ["message"] = [text.Length == 0 ? "Write a reply." : $"The reply must be {TicketReply.MaxMessageLength} characters or fewer."],
            });
        }

        var ticket = await data.FindAsync(id, cancellationToken);
        if (ticket is null)
        {
            return new(AdminOutcomeKind.NotFound);
        }

        var now = DateTime.UtcNow;
        ticket.AddAdminReply(actor.UserId, actor.Name, text, now);
        admin.AddAudit(Audit(actor, AdminActions.ReplyToTicket, ticket.Id, null, now));
        await data.SaveChangesAsync(cancellationToken);
        return new(AdminOutcomeKind.Success, ticket);
    }

    public async Task<TicketOutcome> ChangeStatusAsync(int id, string? status, AdminActor actor, CancellationToken cancellationToken)
    {
        var parsed = ParseStatus(status);
        if (parsed is null)
        {
            return new(AdminOutcomeKind.Validation, Errors: new() { ["status"] = ["Choose Open, InReview or Resolved."] });
        }

        var ticket = await data.FindAsync(id, cancellationToken);
        if (ticket is null)
        {
            return new(AdminOutcomeKind.NotFound);
        }

        var now = DateTime.UtcNow;
        if (!ticket.TryChangeStatus(parsed.Value, now))
        {
            return new(AdminOutcomeKind.Conflict, Detail: $"This ticket is already {parsed.Value}.");
        }

        admin.AddAudit(Audit(actor, AdminActions.ChangeTicketStatus, ticket.Id, parsed.Value.ToString(), now));
        await data.SaveChangesAsync(cancellationToken);
        return new(AdminOutcomeKind.Success, ticket);
    }

    public static TicketType? ParseType(string? value) => ParseName<TicketType>(value);

    public static TicketStatus? ParseStatus(string? value) => ParseName<TicketStatus>(value);

    // Names only: "7" would otherwise parse to an enum value that doesn't exist.
    private static T? ParseName<T>(string? value) where T : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && !int.TryParse(value, out _)
        && Enum.TryParse<T>(value.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : null;

    private static AdminAuditEntry Audit(AdminActor actor, string action, int ticketId, string? reason, DateTime now) => new()
    {
        AdminUserId = actor.UserId,
        AdminName = actor.Name,
        Action = action,
        TargetType = "Ticket",
        TargetId = ticketId.ToString(),
        Reason = reason,
        CreatedAt = now,
    };
}
