using HireNow.Domain;

namespace HireNow.Application.Admin;

/// <summary>The admin who is acting, for the audit log.</summary>
public sealed record AdminActor(string UserId, string Name);

public sealed record Paged<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record AdminUser(string Id, string Name, string? Email, string Role, string Status, DateTime? JoinedAt);

public sealed record AdminServiceItem(
    int Id,
    string Title,
    string Category,
    string SellerId,
    string SellerName,
    bool SellerSuspended,
    string Status,
    bool Hidden,
    string? HiddenReason,
    DateTime? HiddenAt);

public enum AdminServiceFilter { All, Draft, Published, Unpublished, Hidden }

public enum AdminOutcomeKind { Success, NotFound, Validation, Conflict }

public sealed record AdminOutcome(AdminOutcomeKind Kind, string? Detail = null, Dictionary<string, string[]>? Errors = null)
{
    public static readonly AdminOutcome Success = new(AdminOutcomeKind.Success);
}

public sealed class AdminService(IAdminData data, IUserDirectory directory)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxReasonLength = 500;

    public const string StatusActive = "Active";
    public const string StatusSuspended = "Suspended";
    public const string NoRole = "None";

    // Shown when a seller hasn't filled in their profile yet, as on the public pages.
    private const string UnnamedSeller = "Service provider";

    public async Task<Paged<AdminUser>> GetUsersAsync(string? search, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var (number, size) = Normalize(page, pageSize);
        var result = await directory.SearchAsync(Trim(search), (number - 1) * size, size, cancellationToken);

        var ids = result.Users.Select(user => user.Id).ToArray();
        var suspended = await data.GetSuspendedUserIdsAsync(ids, cancellationToken);
        var names = await data.GetDisplayNamesAsync(ids, cancellationToken);

        var users = result.Users.Select(user => new AdminUser(
            user.Id,
            names.TryGetValue(user.Id, out var displayName) ? displayName : NameOf(user),
            user.Email,
            user.Role ?? NoRole,
            suspended.Contains(user.Id) || !user.Enabled ? StatusSuspended : StatusActive,
            user.CreatedAt)).ToArray();

        return new(users, result.Total, number, size);
    }

    public async Task<AdminOutcome> SuspendUserAsync(string userId, string? reason, AdminActor admin, CancellationToken cancellationToken)
    {
        if (userId == admin.UserId)
        {
            return new(AdminOutcomeKind.Conflict, "You can't suspend your own account.");
        }

        var trimmed = Trim(reason);
        if (trimmed is { Length: > MaxReasonLength })
        {
            return ReasonTooLong();
        }

        if (await data.IsSuspendedAsync(userId, cancellationToken))
        {
            return new(AdminOutcomeKind.Conflict, "This user is already suspended.");
        }

        // Keycloak first: if it fails, nothing is recorded and the admin can simply try again.
        if (!await directory.SetEnabledAsync(userId, enabled: false, cancellationToken))
        {
            return new(AdminOutcomeKind.NotFound);
        }

        var now = DateTime.UtcNow;
        data.AddSuspension(new UserSuspension { UserId = userId, Reason = trimmed, SuspendedAt = now, SuspendedBy = admin.UserId });
        data.AddAudit(Audit(admin, AdminActions.SuspendUser, "User", userId, trimmed, now));
        await data.SaveChangesAsync(cancellationToken);
        return AdminOutcome.Success;
    }

    public async Task<AdminOutcome> ReactivateUserAsync(string userId, AdminActor admin, CancellationToken cancellationToken)
    {
        var suspension = await data.FindSuspensionAsync(userId, cancellationToken);
        if (suspension is null)
        {
            return new(AdminOutcomeKind.Conflict, "This user isn't suspended.");
        }

        if (!await directory.SetEnabledAsync(userId, enabled: true, cancellationToken))
        {
            return new(AdminOutcomeKind.NotFound);
        }

        data.RemoveSuspension(suspension);
        data.AddAudit(Audit(admin, AdminActions.ReactivateUser, "User", userId, null, DateTime.UtcNow));
        await data.SaveChangesAsync(cancellationToken);
        return AdminOutcome.Success;
    }

    public async Task<Paged<AdminServiceItem>> GetServicesAsync(string? search, AdminServiceFilter filter, int? page, int? pageSize,
                                                                CancellationToken cancellationToken)
    {
        var (number, size) = Normalize(page, pageSize);
        var (rows, total) = await data.SearchServicesAsync(Trim(search), filter, (number - 1) * size, size, cancellationToken);

        var items = rows.Select(row => new AdminServiceItem(
            row.Listing.Id,
            row.Listing.Title,
            row.Listing.Category.Name,
            row.Listing.UserId,
            string.IsNullOrWhiteSpace(row.SellerName) ? UnnamedSeller : row.SellerName,
            row.SellerSuspended,
            row.Listing.Status.ToString(),
            row.Listing.IsHidden,
            row.Listing.HiddenReason,
            row.Listing.HiddenAt)).ToArray();

        return new(items, total, number, size);
    }

    public async Task<AdminOutcome> HideServiceAsync(int id, string? reason, AdminActor admin, CancellationToken cancellationToken)
    {
        var trimmed = Trim(reason);
        if (string.IsNullOrEmpty(trimmed))
        {
            return new(AdminOutcomeKind.Validation, Errors: new() { ["reason"] = ["Give the seller a reason."] });
        }

        if (trimmed.Length > MaxReasonLength)
        {
            return ReasonTooLong();
        }

        var listing = await data.FindListingAsync(id, cancellationToken);
        if (listing is null)
        {
            return new(AdminOutcomeKind.NotFound);
        }

        var now = DateTime.UtcNow;
        if (!listing.TryHide(trimmed, now))
        {
            return new(AdminOutcomeKind.Conflict, "This service is already hidden.");
        }

        data.AddAudit(Audit(admin, AdminActions.HideService, "Service", id.ToString(), trimmed, now));
        await data.SaveChangesAsync(cancellationToken);
        return AdminOutcome.Success;
    }

    public async Task<AdminOutcome> RestoreServiceAsync(int id, AdminActor admin, CancellationToken cancellationToken)
    {
        var listing = await data.FindListingAsync(id, cancellationToken);
        if (listing is null)
        {
            return new(AdminOutcomeKind.NotFound);
        }

        if (!listing.TryRestore())
        {
            return new(AdminOutcomeKind.Conflict, "This service isn't hidden.");
        }

        data.AddAudit(Audit(admin, AdminActions.RestoreService, "Service", id.ToString(), null, DateTime.UtcNow));
        await data.SaveChangesAsync(cancellationToken);
        return AdminOutcome.Success;
    }

    public async Task<Paged<AdminAuditEntry>> GetAuditLogAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var (number, size) = Normalize(page, pageSize);
        var (entries, total) = await data.GetAuditLogAsync((number - 1) * size, size, cancellationToken);
        return new(entries, total, number, size);
    }

    private static (int Page, int PageSize) Normalize(int? page, int? pageSize) =>
        (Math.Max(page ?? 1, 1), Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize));

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NameOf(DirectoryUser user)
    {
        var fullName = $"{user.FirstName} {user.LastName}".Trim();
        return fullName.Length > 0 ? fullName : user.Username;
    }

    private static AdminOutcome ReasonTooLong() => new(AdminOutcomeKind.Validation,
        Errors: new() { ["reason"] = [$"The reason must be {MaxReasonLength} characters or fewer."] });

    private static AdminAuditEntry Audit(AdminActor admin, string action, string targetType, string targetId, string? reason, DateTime now) => new()
    {
        AdminUserId = admin.UserId,
        AdminName = admin.Name,
        Action = action,
        TargetType = targetType,
        TargetId = targetId,
        Reason = reason,
        CreatedAt = now,
    };
}
