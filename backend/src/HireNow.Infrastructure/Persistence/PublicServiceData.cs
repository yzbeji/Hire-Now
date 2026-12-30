using HireNow.Application.Search;
using HireNow.Infrastructure.Search;
using Microsoft.Extensions.Logging;
using HireNow.Application.PublicServices;
using HireNow.Domain;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class PublicServiceData(HireNowDbContext db, ILogger<PublicServiceData> logger,
    Lazy<IEmbeddingGenerator>? generator = null) : IPublicServiceData
{
    public Task<Profile?> FindProfileAsync(string userId, CancellationToken cancellationToken)
    {
        return db.Profiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
    }

    public async Task<IReadOnlyList<Listing>> GetPublishedServicesAsync(string userId, CancellationToken cancellationToken)
    {
        return await db.Listings
            .Include(l => l.Category)
            .PubliclyVisible(db)
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<Listing?> FindPublishedServiceAsync(int id, CancellationToken cancellationToken)
    {
        return db.Listings
            .Include(l => l.Category)
            .PubliclyVisible(db)
            .SingleOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    public Task<string?> GetSellerNameAsync(string userId, CancellationToken cancellationToken)
    {
        return db.Profiles
            .Where(p => p.UserId == userId)
            .Select(p => p.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Listing>> SearchPublishedServicesAsync(string? query, CancellationToken cancellationToken)
    {
        IQueryable<Listing> listings = db.Listings
            .AsNoTracking()
            .Include(l => l.Category)
            .PubliclyVisible(db);

        if (string.IsNullOrWhiteSpace(query))
        {
            return await listings.OrderByDescending(l => l.Id).ToListAsync(cancellationToken);
        }

        (string? version, float[]? vector) = EmbedQuery(query);

        var ranker = new SearchRanker(query, vector);

        if (vector is null)
        {
            await foreach (var listing in listings.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                ranker.Add(listing, null);
            }
        }
        else
        {
            IQueryable<ListingEmbedding> modelEmbeddings = db.ListingEmbeddings
                .AsNoTracking()
                .Where(embedding => embedding.ModelVersion == version);

            // Keep every visible listing, even while the worker is preparing its embedding.
            IQueryable<SearchCandidate> candidates = listings.LeftJoin(
                modelEmbeddings,
                listing => listing.Id,
                embedding => embedding.ListingId,
                (listing, embedding) => new SearchCandidate(listing, embedding));

            await foreach (SearchCandidate candidate in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                byte[]? vectorBytes = GetCurrentVector(candidate.Listing, candidate.StoredEmbedding);
                ranker.Add(candidate.Listing, vectorBytes);
            }
        }

        return ranker.Results();
    }

    private sealed record SearchCandidate(Listing Listing, ListingEmbedding? StoredEmbedding);

    private static byte[]? GetCurrentVector(Listing listing, ListingEmbedding? storedEmbedding)
    {
        if (storedEmbedding is null)
        {
            return null;
        }

        string text = ListingText.Format(listing.Title, listing.Category.Name, listing.Description);
        string currentHash = ListingText.Hash(text);

        // A seller may have edited the listing since the worker last processed it
        if (storedEmbedding.ContentHash != currentHash)
        {
            return null;
        }

        return storedEmbedding.Embedding;
    }

    private (string? Version, float[]? Vector) EmbedQuery(string query)
    {
        if (generator is null || query.Length < 3 || !query.Any(char.IsLetterOrDigit))
        {
            return (null, null);
        }
        try
        {
            var model = generator.Value;
            return (model.ModelVersion, model.Generate(query));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Query embedding unavailable. Using keyword ranking.");
            return (null, null);
        }
    }
}
