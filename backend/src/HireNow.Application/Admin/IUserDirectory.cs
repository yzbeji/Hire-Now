namespace HireNow.Application.Admin;

/// <summary>A user account as the identity provider (Keycloak) knows it.</summary>
public sealed record DirectoryUser(
    string Id,
    string Username,
    string? Email,
    string? FirstName,
    string? LastName,
    bool Enabled,
    DateTime? CreatedAt,
    string? Role);

public sealed record DirectoryPage(IReadOnlyList<DirectoryUser> Users, int Total);

/// <summary>Reads and changes accounts in the identity provider. Implemented with Keycloak's admin API.</summary>
public interface IUserDirectory
{
    /// <summary>One page of users whose username, email or name contains <paramref name="search"/>, plus the total that match.</summary>
    Task<DirectoryPage> SearchAsync(string? search, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Every user with their role and join date, for the platform statistics (HN-31).</summary>
    Task<IReadOnlyList<DirectoryUser>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Enables or disables sign-in. Disabling also ends the user's sessions. Returns false if the user doesn't exist.</summary>
    Task<bool> SetEnabledAsync(string userId, bool enabled, CancellationToken cancellationToken);
}
