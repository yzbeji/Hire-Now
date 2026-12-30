using System.ComponentModel.DataAnnotations;

namespace HireNow.Domain;

public sealed class SavedListing
{
    [Key]
    public int Id { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Required]
    public string UserId { get; set; } = null!;

    [Required]
    public int ServiceId { get; set; }

    public Listing Service { get; set; } = null!;
}