namespace HireNow.Domain;

public sealed class ListingEmbedding
{
    public int ListingId { get; set; }
    public required string ModelVersion { get; set; }
    public required string ContentHash { get; set; }
    public required byte[] Embedding { get; set; }
    public DateTime UpdatedAt { get; set; }
}
