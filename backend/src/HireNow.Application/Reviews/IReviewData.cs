using HireNow.Domain;

namespace HireNow.Application.Reviews;

public sealed record ReviewItem(string AuthorName, int Stars, string Comment, DateTime CreatedAt);
public sealed record Rating(double Average, int Count);

public interface IReviewData
{
    Task<Review?> FindAsync(int orderId, bool isClientReview, CancellationToken cancellationToken);
    Task<bool> SaveAsync(Review review, bool isEdit, CancellationToken cancellationToken);
    Task<ReviewItem[]> GetServiceReviewsAsync(int listingId, CancellationToken cancellationToken);
    Task<ReviewItem[]> GetSellerReviewsAsync(string sellerId, CancellationToken cancellationToken);
    Task<ReviewItem[]> GetClientReviewsAsync(string buyerId, CancellationToken cancellationToken);
    Task<Dictionary<int, Rating>> GetServiceRatingsAsync(int[] listingIds, CancellationToken cancellationToken);
    Task<Dictionary<string, double>> GetClientRatingsAsync(string[] buyerIds, CancellationToken cancellationToken);
}
