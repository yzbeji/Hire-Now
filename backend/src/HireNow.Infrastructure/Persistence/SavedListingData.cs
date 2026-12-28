using HireNow.Application.Listings;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class SavedListingData(HireNowDbContext db) : ISavedListingData
{
    public async Task<IReadOnlyList<SavedListing>> GetByUserAsync(string userId, CancellationToken cancellationToken) =>
        await db.SavedListings
            .AsNoTracking()
            .Include(savedListing => savedListing.Service)
            .ThenInclude(service => service.Category)
            .Where(savedListing => savedListing.UserId == userId)
            .OrderByDescending(savedListing => savedListing.Id)
            .ToListAsync(cancellationToken);

    public Task<SavedListing?> FindAsync(string userId, int serviceId, CancellationToken cancellationToken) =>
        db.SavedListings.SingleOrDefaultAsync(
            savedListing => savedListing.UserId == userId && savedListing.ServiceId == serviceId,
            cancellationToken);

    public Task<Listing?> FindPublishedServiceAsync(int serviceId, CancellationToken cancellationToken) =>
        db.Listings
            .Include(listing => listing.Category)
            .SingleOrDefaultAsync(
                listing => listing.Id == serviceId && listing.Status == ListingStatus.Published,
                cancellationToken);

    public void Add(SavedListing savedListing) => db.SavedListings.Add(savedListing);
    public void Remove(SavedListing savedListing) => db.SavedListings.Remove(savedListing);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
