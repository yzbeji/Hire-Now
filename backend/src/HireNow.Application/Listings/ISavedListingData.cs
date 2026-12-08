using HireNow.Domain;

namespace HireNow.Application.Listings;

public interface ISavedListingData
{
    Task<IReadOnlyList<SavedListing>> GetByUserAsync(string userId, CancellationToken cancellationToken);
    Task<SavedListing?> FindAsync(string userId, int serviceId, CancellationToken cancellationToken);
    Task<Listing?> FindPublishedServiceAsync(int serviceId, CancellationToken cancellationToken);
    void Add(SavedListing savedListing);
    void Remove(SavedListing savedListing);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
