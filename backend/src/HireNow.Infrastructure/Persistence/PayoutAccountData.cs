using HireNow.Application.Payments;
using HireNow.Domain;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class PayoutAccountData(HireNowDbContext db) : IPayoutAccountData
{
    public Task<PayoutAccount?> FindByUserAsync(string userId, CancellationToken cancellationToken) =>
        db.PayoutAccounts.SingleOrDefaultAsync(account => account.UserId == userId, cancellationToken);

    public Task<PayoutAccount?> FindByStripeAccountAsync(string stripeAccountId, CancellationToken cancellationToken) =>
        db.PayoutAccounts.SingleOrDefaultAsync(account => account.StripeAccountId == stripeAccountId, cancellationToken);

    public async Task<bool> TryAddAsync(PayoutAccount account, CancellationToken cancellationToken)
    {
        var entry = db.PayoutAccounts.Add(account);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // The unique index on UserId rejected a duplicate.
            entry.State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
