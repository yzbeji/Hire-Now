using HireNow.Domain;
using System.Text.RegularExpressions;

namespace HireNow.Application.Search;

public sealed class SearchRanker(string query, float[]? queryVector)
{
    private const float MinimumSimilarity = 0.35f;
    private const float MinimumKeywordRelevance = 0.30f;
    private const float SemanticWeight = 0.80f;
    private const float KeywordWeight = 0.20f;
    private static readonly HashSet<string> StopWords = new(
        "a an the i me my we our you to for of and in on at with is are need want someone who can please up".Split(' '));
    private readonly string phrase = Normalize(query);
    private readonly string[] terms = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(word => !StopWords.Contains(word)).Distinct().ToArray();
    private readonly List<MatchScore> matches = [];

    private sealed record MatchScore(Listing Listing, bool Exact, float Score, float Similarity);

    public void Add(Listing listing, byte[]? embedding)
    {
        string title = Normalize(listing.Title);
        bool exactTitle = phrase.Length > 0 && title == phrase;
        float keywordRelevance = CalculateKeywordRelevance(title, listing.Category.Name, listing.Description);
        float similarity = CalculateSimilarity(embedding);

        // A weak word match can refine a semantic result, but cannot qualify on its own.
        if (!exactTitle && similarity == 0 && keywordRelevance < MinimumKeywordRelevance)
        {
            return;
        }

        // Both signals use a 0–1 scale. Keep their magnitudes when combining them.
        float score = SemanticWeight * similarity + KeywordWeight * keywordRelevance;
        matches.Add(new MatchScore(listing, exactTitle, score, similarity));
    }

    private float CalculateKeywordRelevance(string title, string category, string description)
    {
        if (terms.Length == 0)
        {
            return 0;
        }

        string[] titleWords = title.Split(' ');
        string[] categoryWords = Normalize(category).Split(' ');
        string[] descriptionWords = Normalize(description).Split(' ');

        // Count each distinct query term once, using its strongest match
        float total = 0;
        foreach (string term in terms)
        {
            if (titleWords.Contains(term))
            {
                total += 1f;
            }
            else if (categoryWords.Contains(term))
            {
                total += 0.75f;
            }
            else if (descriptionWords.Contains(term))
            {
                total += 0.5f;
            }
            else if (term.Length >= 3 && titleWords.Any(word => word.StartsWith(term, StringComparison.Ordinal)))
            {
                total += 0.5f;
            }
        }

        return total / terms.Length;
    }

    private float CalculateSimilarity(byte[]? embedding)
    {
        if (queryVector is null || embedding is null)
        {
            return 0;
        }

        if (embedding.Length != queryVector.Length * sizeof(float))
        {
            return 0;
        }

        // Copy the stored bytes back into floats, reversing StageEmbedding
        float[] listingVector = new float[queryVector.Length];
        Buffer.BlockCopy(embedding, 0, listingVector, 0, embedding.Length);

        // MiniLmGenerator.Generate() normalizes both the listing and query vectors to length 1
        // so we only need the dot product
        float similarity = 0;
        for (int dimension = 0; dimension < listingVector.Length; dimension++)
        {
            similarity += listingVector[dimension] * queryVector[dimension];
        }

        if (!float.IsFinite(similarity) || similarity < MinimumSimilarity)
        {
            return 0;
        }

        return similarity;
    }

    public IReadOnlyList<Listing> Results()
    {
        return matches
            .OrderByDescending(match => match.Exact)
            .ThenByDescending(match => match.Score)
            .ThenByDescending(match => match.Similarity)
            .ThenByDescending(match => match.Listing.Id)
            .Select(match => match.Listing)
            .ToArray();
    }

    private static string Normalize(string value)
    {
        return Regex.Replace(value.ToLowerInvariant(), @"[^\p{L}\p{N}+#.]+|\.(?![\p{L}\p{N}])", " ").Trim();
    }
}
