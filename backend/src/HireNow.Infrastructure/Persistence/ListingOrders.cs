using HireNow.Application.Listings;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class ListingOrders(HireNowDbContext db) : IListingOrders
{
    public Task<bool> HasActiveOrdersAsync(int listingId, CancellationToken cancellationToken)
    {
        return db.Orders.AnyAsync(order => order.ListingId == listingId
            && order.Status != OrderStatus.Declined
            && order.Status != OrderStatus.Cancelled
            && order.Status != OrderStatus.Completed, cancellationToken);
    }
}
