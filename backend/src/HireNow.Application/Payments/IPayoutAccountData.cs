using HireNow.Domain;

namespace HireNow.Application.Payments;

public interface IPayoutAccountData
{
    Task<PayoutAccount?> FindByUserAsync(string userId, CancellationToken cancellationToken);
    Task<PayoutAccount?> FindByStripeAccountAsync(string stripeAccountId, CancellationToken cancellationToken);

    /// <summary>False when the user already has a payout account, for example from a concurrent request.</summary>
    Task<bool> TryAddAsync(PayoutAccount account, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
