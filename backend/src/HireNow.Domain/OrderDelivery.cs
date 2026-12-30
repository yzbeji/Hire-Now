using System.ComponentModel.DataAnnotations;

namespace HireNow.Domain;

/// <summary>The seller's proof of completion for an order (HN-22): a message plus a file, a link, or both.</summary>
public class OrderDelivery
{
    public const int MaxFileBytes = 20 * 1024 * 1024;

    public int Id { get; set; }

    public int OrderId { get; set; }

    public Order? Order { get; set; }

    [MaxLength(2000)]
    public required string Message { get; set; }

    [MaxLength(2048)]
    public string? Link { get; set; }

    [MaxLength(255)]
    public string? FileName { get; set; }

    [MaxLength(255)]
    public string? FileContentType { get; set; }

    public long? FileSize { get; set; }

    // Kept in SQL Server, so it needs no extra storage service and is backed up with the rest of the order.
    public byte[]? FileContent { get; set; }

    public DateTime DeliveredAt { get; set; } = DateTime.UtcNow;
}
