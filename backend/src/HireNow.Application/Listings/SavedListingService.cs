using HireNow.Domain;

namespace HireNow.Application.Listings;

public sealed class SavedListingService(ISavedListingData data)
{
    public Task<IReadOnlyList<SavedListing>> GetMineAsync(string userId, CancellationToken cancellationToken) =>
        data.GetByUserAsync(userId, cancellationToken);

    public async Task<bool> SaveAsync(string userId, int serviceId, CancellationToken cancellationToken)
    {
        if (await data.FindAsync(userId, serviceId, cancellationToken) is not null)
        {
            return true;
        }

        var service = await data.FindPublishedServiceAsync(serviceId, cancellationToken);
        if (service is null)
        {
            return false;
        }

        data.Add(new SavedListing { UserId = userId, ServiceId = serviceId, Service = service });
        await data.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RemoveAsync(string userId, int serviceId, CancellationToken cancellationToken)
    {
        var savedListing = await data.FindAsync(userId, serviceId, cancellationToken);
        if (savedListing is null)
        {
            return;
        }

        data.Remove(savedListing);
        await data.SaveChangesAsync(cancellationToken);
    }
}
