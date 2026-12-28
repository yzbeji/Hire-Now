using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Infrastructure.Persistence;

internal static class PublicListings
{
    /// <summary>
    /// Listings anyone may see and request: Published, not hidden by an admin, and from a seller who isn't suspended (HN-30).
    /// </summary>
    public static IQueryable<Listing> PubliclyVisible(this IQueryable<Listing> listings, HireNowDbContext db) =>
        listings.Where(listing => listing.Status == ListingStatus.Published
            && listing.HiddenAt == null
            && !db.UserSuspensions.Any(suspension => suspension.UserId == listing.UserId));
}
