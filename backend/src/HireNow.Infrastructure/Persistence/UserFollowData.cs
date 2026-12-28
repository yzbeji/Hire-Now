using HireNow.Application.Users;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class UserFollowData(HireNowDbContext db) : IUserFollowData
{
    public async Task<IReadOnlyList<string>> GetFollowingUserIdsAsync(
        string followerUserId,
        CancellationToken cancellationToken) =>
        await db.UserFollows
            .AsNoTracking()
            .Where(userFollow => userFollow.FollowerUserId == followerUserId)
            .OrderBy(userFollow => userFollow.FollowedUserId)
            .Select(userFollow => userFollow.FollowedUserId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Listing>> GetFollowingFeedAsync(
        string followerUserId,
        CancellationToken cancellationToken) =>
        await db.Listings
            .AsNoTracking()
            .Include(listing => listing.Category)
            .Where(listing =>
                listing.Status == ListingStatus.Published &&
                db.UserFollows.Any(userFollow =>
                    userFollow.FollowerUserId == followerUserId &&
                    userFollow.FollowedUserId == listing.UserId))
            .OrderByDescending(listing => listing.Id)
            .ToListAsync(cancellationToken);

    public Task<int> GetFollowerCountAsync(string followedUserId, CancellationToken cancellationToken) =>
        db.UserFollows.CountAsync(userFollow => userFollow.FollowedUserId == followedUserId, cancellationToken);

    public Task<UserFollow?> FindAsync(
        string followerUserId,
        string followedUserId,
        CancellationToken cancellationToken) =>
        db.UserFollows.SingleOrDefaultAsync(
            userFollow => userFollow.FollowerUserId == followerUserId &&
                          userFollow.FollowedUserId == followedUserId,
            cancellationToken);

    public async Task<bool> SellerExistsAsync(string sellerUserId, CancellationToken cancellationToken) =>
        await db.Profiles.AnyAsync(profile => profile.UserId == sellerUserId, cancellationToken) ||
        await db.Listings.AnyAsync(listing => listing.UserId == sellerUserId, cancellationToken);

    public void Add(UserFollow userFollow) => db.UserFollows.Add(userFollow);
    public void Remove(UserFollow userFollow) => db.UserFollows.Remove(userFollow);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
