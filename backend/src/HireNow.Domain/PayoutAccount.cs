using HireNow.Domain.Enums;

namespace HireNow.Domain;

/// <summary>A seller's Stripe connected account, which receives their payouts.</summary>
public class PayoutAccount
{
    public int Id { get; set; }

    public required string UserId { get; set; }

    public required string StripeAccountId { get; set; }

    public PayoutStatus Status { get; set; } = PayoutStatus.Pending;
}
