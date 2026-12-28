using HireNow.Domain.Enums;

namespace HireNow.Domain;

/// <summary>Feedback or a complaint a user sent to the admins (HN-32).</summary>
public class SupportTicket
{
    public const int MaxSubjectLength = 200;
    public const int MaxDescriptionLength = 4000;

    public int Id { get; set; }

    /// <summary>Who sent it.</summary>
    public required string UserId { get; set; }

    public TicketType Type { get; set; }

    public TicketStatus Status { get; private set; } = TicketStatus.Open;

    public required string Subject { get; set; }

    public required string Description { get; set; }

    /// <summary>The order it is about, if any. Only one of the sender's own orders.</summary>
    public int? OrderId { get; set; }

    public Order? Order { get; set; }

    /// <summary>The user it is about, if any.</summary>
    public string? ReportedUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>When it was sent, last replied to or last changed status.</summary>
    public DateTime UpdatedAt { get; set; }

    public List<TicketReply> Replies { get; } = [];

    /// <summary>Moves the ticket to <paramref name="status"/>. Returns false if it already has it.</summary>
    public bool TryChangeStatus(TicketStatus status, DateTime now)
    {
        if (Status == status)
        {
            return false;
        }

        Status = status;
        UpdatedAt = now;
        return true;
    }

    /// <summary>An admin's answer. An Open ticket moves to In review, since someone is now looking at it.</summary>
    public TicketReply AddAdminReply(string adminId, string adminName, string message, DateTime now)
    {
        var reply = new TicketReply { AuthorId = adminId, AuthorName = adminName, Message = message, CreatedAt = now };
        Replies.Add(reply);
        if (Status == TicketStatus.Open)
        {
            Status = TicketStatus.InReview;
        }

        UpdatedAt = now;
        return reply;
    }
}

public class TicketReply
{
    public const int MaxMessageLength = 2000;

    public int Id { get; set; }

    public int TicketId { get; set; }

    public required string AuthorId { get; set; }

    public required string AuthorName { get; set; }

    public required string Message { get; set; }

    public DateTime CreatedAt { get; set; }
}
