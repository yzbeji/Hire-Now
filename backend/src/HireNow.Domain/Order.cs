using System.ComponentModel.DataAnnotations;
using HireNow.Domain.Enums;

namespace HireNow.Domain;

public class Order
{
    public int Id { get; set; }

    public int ListingId { get; set; }

    public Listing? Listing { get; set; }

    [Required]
    public required string BuyerId { get; set; }

    [Required]
    public required string SellerId { get; set; }

    [Required]
    [MaxLength(2000)]
    public required string Requirements { get; set; }

    public DateTime? DesiredDeadline { get; set; }

    public decimal? Budget { get; set; }

    public long? FinalPrice { get; set; }

    public DateOnly? DeliveryDate { get; set; }

    [MaxLength(2000)]
    public string? DeclineReason { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Requested;

    [MaxLength(255)]
    public string? StripeCheckoutSessionId { get; set; }

    [MaxLength(255)]
    public string? StripePaymentIntentId { get; set; }

    /// <summary>Set once the seller has been paid. A completed order without it shows "Payout pending".</summary>
    [MaxLength(255)]
    public string? StripeTransferId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
