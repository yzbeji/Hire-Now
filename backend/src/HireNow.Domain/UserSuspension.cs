namespace HireNow.Domain;

/// <summary>
/// A user an admin has suspended (HN-30). While this row exists the API rejects the user's tokens
/// and their services are hidden from search. Reactivating the user deletes it.
/// </summary>
public class UserSuspension
{
    public required string UserId { get; set; }

    public string? Reason { get; set; }

    public DateTime SuspendedAt { get; set; }

    public required string SuspendedBy { get; set; }
}
