using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Reviews;

public sealed record ReviewInput(int Stars, string? Comment);
public sealed record OrderReview(int? Stars, string? Comment, bool CanCreate, bool CanEdit);

public sealed class ReviewService(IReviewData data)
{
    public Task<ReviewItem[]> GetServiceReviewsAsync(int listingId, CancellationToken cancellationToken) =>
        data.GetServiceReviewsAsync(listingId, cancellationToken);

    public Task<ReviewItem[]> GetSellerReviewsAsync(string sellerId, CancellationToken cancellationToken) =>
        data.GetSellerReviewsAsync(sellerId, cancellationToken);

    public Task<ReviewItem[]> GetClientReviewsAsync(string buyerId, CancellationToken cancellationToken) =>
        data.GetClientReviewsAsync(buyerId, cancellationToken);

    public Task<Dictionary<int, Rating>> GetServiceRatingsAsync(int[] listingIds, CancellationToken cancellationToken) =>
        data.GetServiceRatingsAsync(listingIds, cancellationToken);

    public Task<Dictionary<string, double>> GetClientRatingsAsync(string[] buyerIds, CancellationToken cancellationToken) =>
        data.GetClientRatingsAsync(buyerIds, cancellationToken);

    public async Task<OrderReview> GetStateAsync(Order order, bool isClientReview,
        IReadOnlyList<OrderStatusHistory> history, CancellationToken cancellationToken)
    {
        Review? review = await data.FindAsync(order.Id, isClientReview, cancellationToken);
        return GetState(order, isClientReview, history, review, DateTime.UtcNow);
    }

    private static OrderReview GetState(Order order, bool isClientReview,
        IReadOnlyList<OrderStatusHistory> history, Review? review, DateTime now)
    {
        bool completed = order.Status == OrderStatus.Completed;
        if (review is not null)
        {
            // Editing never resets the seven-day window.
            bool canEdit = completed && !isClientReview && now < review.CreatedAt.AddDays(7);
            return new OrderReview(review.Stars, review.Comment, false, canEdit);
        }

        DateTime? completedAt = history.Where(entry => entry.Status == OrderStatus.Completed)
            .Max(entry => (DateTime?)entry.ChangedAt);
        bool inWindow = completedAt <= now && now < completedAt?.AddDays(30);
        return new OrderReview(null, null, completed && (isClientReview || inWindow), false);
    }

    public async Task<bool> TrySaveAsync(Order order, bool isClientReview, bool isEdit, ReviewInput input,
        IReadOnlyList<OrderStatusHistory> history, CancellationToken cancellationToken)
    {
        Review? review = await data.FindAsync(order.Id, isClientReview, cancellationToken);
        DateTime now = DateTime.UtcNow;
        OrderReview state = GetState(order, isClientReview, history, review, now);
        if (isEdit ? !state.CanEdit : !state.CanCreate)
        {
            return false;
        }

        review ??= new Review
        {
            OrderId = order.Id,
            IsClientReview = isClientReview,
            CreatedAt = now,
            Comment = string.Empty
        };
        review.Stars = input.Stars;
        review.Comment = input.Comment!.Trim();
        return await data.SaveAsync(review, isEdit, cancellationToken);
    }
}
