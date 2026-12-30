namespace HireNow.Domain;

/// <summary>One admin action: who did what to which user or service, and when (HN-30).</summary>
public class AdminAuditEntry
{
    public long Id { get; set; }

    public required string AdminUserId { get; set; }

    public required string AdminName { get; set; }

    /// <summary>One of <see cref="AdminActions"/>.</summary>
    public required string Action { get; set; }

    /// <summary>"User", "Service" or "Ticket".</summary>
    public required string TargetType { get; set; }

    public required string TargetId { get; set; }

    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; }
}

public static class AdminActions
{
    public const string SuspendUser = "SuspendUser";
    public const string ReactivateUser = "ReactivateUser";
    public const string HideService = "HideService";
    public const string RestoreService = "RestoreService";
    public const string ReplyToTicket = "ReplyToTicket";
    public const string ChangeTicketStatus = "ChangeTicketStatus";
}
