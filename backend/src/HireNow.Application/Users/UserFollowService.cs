using HireNow.Domain;

namespace HireNow.Application.Users;

public sealed class UserFollowService(IUserFollowData data)
{
    public Task<IReadOnlyList<string>> GetFollowingUserIdsAsync(string followerUserId, CancellationToken cancellationToken) =>
        data.GetFollowingUserIdsAsync(followerUserId, cancellationToken);

    public Task<IReadOnlyList<Listing>> GetFollowingFeedAsync(string followerUserId, CancellationToken cancellationToken) =>
        data.GetFollowingFeedAsync(followerUserId, cancellationToken);

    public Task<int> GetFollowerCountAsync(string followedUserId, CancellationToken cancellationToken) =>
        data.GetFollowerCountAsync(followedUserId, cancellationToken);

    public async Task<bool> FollowAsync(string followerUserId, string followedUserId, CancellationToken cancellationToken)
    {
        if (await data.FindAsync(followerUserId, followedUserId, cancellationToken) is not null)
        {
            return true;
        }

        if (!await data.SellerExistsAsync(followedUserId, cancellationToken))
        {
            return false;
        }

        data.Add(new UserFollow { FollowerUserId = followerUserId, FollowedUserId = followedUserId });
        await data.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task UnfollowAsync(string followerUserId, string followedUserId, CancellationToken cancellationToken)
    {
        var userFollow = await data.FindAsync(followerUserId, followedUserId, cancellationToken);
        if (userFollow is null)
        {
            return;
        }

        data.Remove(userFollow);
        await data.SaveChangesAsync(cancellationToken);
    }
}
