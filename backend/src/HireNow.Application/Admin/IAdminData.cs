using HireNow.Domain;

namespace HireNow.Application.Admin;

public sealed record AdminServiceRow(Listing Listing, string? SellerName, bool SellerSuspended);

public interface IAdminData
{
    Task<IReadOnlySet<string>> GetSuspendedUserIdsAsync(IEnumerable<string> userIds, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(IEnumerable<string> userIds, CancellationToken cancellationToken);
    Task<UserSuspension?> FindSuspensionAsync(string userId, CancellationToken cancellationToken);
    Task<bool> IsSuspendedAsync(string userId, CancellationToken cancellationToken);
    void AddSuspension(UserSuspension suspension);
    void RemoveSuspension(UserSuspension suspension);

    /// <summary>Listings whose title, description, category or seller name contains <paramref name="search"/>, newest first.</summary>
    Task<(IReadOnlyList<AdminServiceRow> Rows, int Total)> SearchServicesAsync(
        string? search, AdminServiceFilter filter, int skip, int take, CancellationToken cancellationToken);
    Task<Listing?> FindListingAsync(int id, CancellationToken cancellationToken);

    void AddAudit(AdminAuditEntry entry);
    Task<(IReadOnlyList<AdminAuditEntry> Entries, int Total)> GetAuditLogAsync(int skip, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
