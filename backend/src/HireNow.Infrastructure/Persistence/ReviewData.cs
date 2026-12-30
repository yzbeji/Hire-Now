using HireNow.Application.Reviews;
using HireNow.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class ReviewData(HireNowDbContext db) : IReviewData
{
    public Task<Review?> FindAsync(int orderId, bool isClientReview, CancellationToken cancellationToken)
    {
        return db.Reviews.SingleOrDefaultAsync(review => review.OrderId == orderId
            && review.IsClientReview == isClientReview, cancellationToken);
    }

    public async Task<bool> SaveAsync(Review review, bool isEdit, CancellationToken cancellationToken)
    {
        if (!isEdit)
        {
            db.Reviews.Add(review);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Another submission for the same side of this order won the race.
            return false;
        }
    }

    private IQueryable<Review> ServiceReviews => db.Reviews.Where(review => !review.IsClientReview);
    private IQueryable<Review> ClientReviews => db.Reviews.Where(review => review.IsClientReview);

    public Task<ReviewItem[]> GetServiceReviewsAsync(int listingId, CancellationToken cancellationToken)
    {
        return ReadAsync(ServiceReviews.Where(review => review.Order.ListingId == listingId), cancellationToken);
    }

    public Task<ReviewItem[]> GetSellerReviewsAsync(string sellerId, CancellationToken cancellationToken)
    {
        return ReadAsync(ServiceReviews.Where(review => review.Order.SellerId == sellerId), cancellationToken);
    }

    public Task<ReviewItem[]> GetClientReviewsAsync(string buyerId, CancellationToken cancellationToken)
    {
        return ReadAsync(ClientReviews.Where(review => review.Order.BuyerId == buyerId), cancellationToken);
    }

    private Task<ReviewItem[]> ReadAsync(IQueryable<Review> reviews, CancellationToken cancellationToken)
    {
        var items = from review in reviews
                    let authorId = review.IsClientReview ? review.Order.SellerId : review.Order.BuyerId
                    join profile in db.Profiles on authorId equals profile.UserId into authors
                    from author in authors.DefaultIfEmpty()
                    orderby review.CreatedAt descending, review.OrderId descending
                    select new ReviewItem(
                        author != null && author.DisplayName != "" ? author.DisplayName :
                            (review.IsClientReview ? "Seller" : "Buyer"),
                        review.Stars, review.Comment, DateTime.SpecifyKind(review.CreatedAt, DateTimeKind.Utc));

        return items.ToArrayAsync(cancellationToken);
    }

    public Task<Dictionary<int, Rating>> GetServiceRatingsAsync(int[] listingIds, CancellationToken cancellationToken)
    {
        return ServiceReviews.Where(review => listingIds.Contains(review.Order.ListingId))
            .GroupBy(review => review.Order.ListingId)
            .Select(group => new { Id = group.Key, Average = group.Average(review => review.Stars), Count = group.Count() })
            .ToDictionaryAsync(row => row.Id, row => new Rating(row.Average, row.Count), cancellationToken);
    }

    public Task<Dictionary<string, double>> GetClientRatingsAsync(string[] buyerIds, CancellationToken cancellationToken)
    {
        return ClientReviews.Where(review => buyerIds.Contains(review.Order.BuyerId))
            .GroupBy(review => review.Order.BuyerId)
            .Select(group => new { Id = group.Key, Average = group.Average(review => review.Stars) })
            .ToDictionaryAsync(row => row.Id, row => row.Average, cancellationToken);
    }
}
