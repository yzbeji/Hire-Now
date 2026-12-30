using HireNow.Application.Search;
using HireNow.Domain;
using HireNow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Search;

internal sealed class ListingEmbeddingIndexer(HireNowDbContext db, IEmbeddingGenerator generator)
{
    private const int BatchSize = 32;

    internal sealed record BatchResult(int LastListingId, bool HasMoreListings, int UpdatedCount);

    private sealed record ListingInput(
        int Id, string Title, string Category, string Description, string? StoredHash);

    public async Task<BatchResult> ProcessBatchAsync(int lastListingId, CancellationToken ct)
    {
        var listings = await GetListingsAsync(lastListingId, ct);

        foreach (var listing in listings)
        {
            ct.ThrowIfCancellationRequested();

            var text = ListingText.Format(listing.Title, listing.Category, listing.Description);
            var hash = ListingText.Hash(text);

            if (listing.StoredHash == hash)
            {
                continue;
            }

            var vector = generator.Generate(text);
            StageEmbedding(listing, hash, vector);
        }

        var updatedCount = await db.SaveChangesAsync(ct);
        return new BatchResult(
            LastListingId: listings.LastOrDefault()?.Id ?? lastListingId,
            HasMoreListings: listings.Count == BatchSize,
            UpdatedCount: updatedCount);
    }

    private Task<List<ListingInput>> GetListingsAsync(int lastListingId, CancellationToken ct)
    {
        var version = generator.ModelVersion;

        // Only the stored hash is needed to decide whether to regenerate a vector.
        return db.Listings.PubliclyVisible(db)
            .Where(listing => listing.Id > lastListingId)
            .OrderBy(listing => listing.Id)
            .Take(BatchSize)
            .Select(listing => new ListingInput(
                listing.Id,
                listing.Title,
                listing.Category.Name,
                listing.Description,
                db.ListingEmbeddings
                    .Where(e => e.ListingId == listing.Id && e.ModelVersion == version)
                    .Select(e => e.ContentHash)
                    .SingleOrDefault()))
            .ToListAsync(ct);
    }

    private void StageEmbedding(ListingInput listing, string hash, float[] vector)
    {
        // SQL Server stores the vector as varbinary(max), which EF Core maps to byte[].
        var bytes = new byte[vector.Length * sizeof(float)];

        // Copy from byte 0 of vector to byte 0 of bytes, preserving each float's bits.
        // bytes.Length is the total to copy. MiniLM uses 384 floats × 4 bytes = 1,536 bytes.
        Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);

        var embedding = new ListingEmbedding
        {
            ListingId = listing.Id,
            ModelVersion = generator.ModelVersion,
            ContentHash = hash,
            Embedding = bytes,
            UpdatedAt = DateTime.UtcNow
        };

        if (listing.StoredHash is null)
        {
            db.ListingEmbeddings.Add(embedding);
            return;
        }

        // Reject the update if another worker changed this row since we read it.
        var entry = db.ListingEmbeddings.Update(embedding);
        entry.Property(e => e.ContentHash).OriginalValue = listing.StoredHash;
    }
}
