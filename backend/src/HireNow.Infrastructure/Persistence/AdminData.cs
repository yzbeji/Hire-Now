using HireNow.Application.Admin;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class AdminData(HireNowDbContext db) : IAdminData
{
    public async Task<IReadOnlySet<string>> GetSuspendedUserIdsAsync(IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        return (await db.UserSuspensions
            .Where(suspension => ids.Contains(suspension.UserId))
            .Select(suspension => suspension.UserId)
            .ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        var profiles = await db.Profiles
            .Where(profile => ids.Contains(profile.UserId) && profile.DisplayName != "")
            .Select(profile => new { profile.UserId, profile.DisplayName })
            .ToListAsync(cancellationToken);
        return profiles.ToDictionary(profile => profile.UserId, profile => profile.DisplayName);
    }

    public Task<UserSuspension?> FindSuspensionAsync(string userId, CancellationToken cancellationToken) =>
        db.UserSuspensions.SingleOrDefaultAsync(suspension => suspension.UserId == userId, cancellationToken);

    public Task<bool> IsSuspendedAsync(string userId, CancellationToken cancellationToken) =>
        db.UserSuspensions.AnyAsync(suspension => suspension.UserId == userId, cancellationToken);

    public void AddSuspension(UserSuspension suspension) => db.UserSuspensions.Add(suspension);

    public void RemoveSuspension(UserSuspension suspension) => db.UserSuspensions.Remove(suspension);

    public async Task<(IReadOnlyList<AdminServiceRow> Rows, int Total)> SearchServicesAsync(
        string? search, AdminServiceFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        var rows =
            from listing in db.Listings.AsNoTracking().Include(listing => listing.Category)
            join profile in db.Profiles on listing.UserId equals profile.UserId into profiles
            from profile in profiles.DefaultIfEmpty()
            select new
            {
                Listing = listing,
                SellerName = profile == null ? null : profile.DisplayName,
                SellerSuspended = db.UserSuspensions.Any(suspension => suspension.UserId == listing.UserId),
            };

        rows = filter switch
        {
            AdminServiceFilter.Draft => rows.Where(row => row.Listing.Status == ListingStatus.Draft),
            AdminServiceFilter.Published => rows.Where(row => row.Listing.Status == ListingStatus.Published),
            AdminServiceFilter.Unpublished => rows.Where(row => row.Listing.Status == ListingStatus.Unpublished),
            AdminServiceFilter.Hidden => rows.Where(row => row.Listing.HiddenAt != null),
            _ => rows,
        };

        if (!string.IsNullOrEmpty(search))
        {
            var term = search.ToLower();
            rows = rows.Where(row =>
                row.Listing.Title.ToLower().Contains(term) ||
                row.Listing.Description.ToLower().Contains(term) ||
                row.Listing.Category.Name.ToLower().Contains(term) ||
                (row.SellerName != null && row.SellerName.ToLower().Contains(term)));
        }

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderByDescending(row => row.Listing.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (page.Select(row => new AdminServiceRow(row.Listing, row.SellerName, row.SellerSuspended)).ToArray(), total);
    }

    public Task<Listing?> FindListingAsync(int id, CancellationToken cancellationToken) =>
        db.Listings.SingleOrDefaultAsync(listing => listing.Id == id, cancellationToken);

    public void AddAudit(AdminAuditEntry entry) => db.AdminAuditEntries.Add(entry);

    public async Task<(IReadOnlyList<AdminAuditEntry> Entries, int Total)> GetAuditLogAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var total = await db.AdminAuditEntries.CountAsync(cancellationToken);
        var entries = await db.AdminAuditEntries
            .AsNoTracking()
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        return (entries, total);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
