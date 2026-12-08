using HireNow.Domain;

namespace HireNow.Application.Users;

public interface IUserFollowData
{
    Task<IReadOnlyList<string>> GetFollowingUserIdsAsync(string followerUserId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Listing>> GetFollowingFeedAsync(string followerUserId, CancellationToken cancellationToken);
    Task<int> GetFollowerCountAsync(string followedUserId, CancellationToken cancellationToken);
    Task<UserFollow?> FindAsync(string followerUserId, string followedUserId, CancellationToken cancellationToken);
    Task<bool> SellerExistsAsync(string sellerUserId, CancellationToken cancellationToken);
    void Add(UserFollow userFollow);
    void Remove(UserFollow userFollow);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
