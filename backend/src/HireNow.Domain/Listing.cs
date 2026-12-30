using System.ComponentModel.DataAnnotations;
using HireNow.Domain.Enums;

namespace HireNow.Domain;

public class Listing
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public required string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(5000)]
    public string Description { get; set; } = string.Empty;

    public Category Category { get; set; } = Category.Other;

    [Required]
    public long MinimumPrice { get; set; } = 0;

    [Required]
    public long MaximumPrice { get; set; } = 0;

    [Required]
    public ListingStatus Status { get; set; } = ListingStatus.Draft;

    //to do images

    [Required]
    public required string UserId { get; set; }

    /// <summary>Set when an admin hides the listing (HN-30). A hidden listing stays out of search whatever its status.</summary>
    public DateTime? HiddenAt { get; private set; }

    /// <summary>Why an admin hid the listing. The seller sees it under "My services".</summary>
    [MaxLength(500)]
    public string? HiddenReason { get; private set; }

    public bool IsHidden => HiddenAt is not null;

    public bool IsOwnedBy(string userId) => UserId == userId;

    /// <summary>Hides the listing from everyone but its seller. Returns false if it is already hidden.</summary>
    public bool TryHide(string reason, DateTime now)
    {
        if (IsHidden)
        {
            return false;
        }

        HiddenAt = now;
        HiddenReason = reason;
        return true;
    }

    /// <summary>Lifts an admin's hide. The listing goes back to the status the seller left it in.</summary>
    public bool TryRestore()
    {
        if (!IsHidden)
        {
            return false;
        }

        HiddenAt = null;
        HiddenReason = null;
        return true;
    }

    /// <summary>Makes a draft or unpublished listing visible in search again. Publishing a live listing changes nothing.</summary>
    public void Publish() => Status = ListingStatus.Published;

    /// <summary>Hides a live listing from search. Returns false if it isn't published.</summary>
    public bool TryUnpublish()
    {
        if (Status != ListingStatus.Published)
        {
            return false;
        }

        Status = ListingStatus.Unpublished;
        return true;
    }

    /// <summary>A listing with active orders can't be deleted. The seller has to unpublish it instead.</summary>
    public static bool CanBeDeleted(bool hasActiveOrders) => !hasActiveOrders;

    public static bool IsValidPriceRange(long minimumPrice, long maximumPrice)
    {
        return minimumPrice > 0 && maximumPrice > 0 && minimumPrice <= maximumPrice;
    }
}
