using HireNow.Application.Search;
using HireNow.Domain;

namespace HireNow.Tests;

public class SearchRankerTests
{
    private static Listing Service(int id, string title, string description = "", string category = "Other") =>
        new()
        {
            Id = id, Title = title, Description = description, UserId = "seller",
            Category = new Category { Name = category }
        };

    // Against the unit query [1, 0, ...], the first coordinate equals cosine similarity.
    private static float[] UnitVector(float cosine)
    {
        float[] vector = new float[384];
        vector[0] = cosine;
        vector[1] = MathF.Sqrt(1 - cosine * cosine);
        return vector;
    }

    private static byte[] Embedding(float cosine)
    {
        float[] vector = UnitVector(cosine);
        byte[] bytes = new byte[vector.Length * sizeof(float)];
        Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int[] RankedIds(SearchRanker ranker) =>
        ranker.Results().Select(listing => listing.Id).ToArray();

    [Fact]
    public void Normalized_exact_title_beats_a_match_in_both_rankings()
    {
        var ranker = new SearchRanker("LOGO design!", UnitVector(1));
        ranker.Add(Service(2, "Custom logo design"), Embedding(1));
        ranker.Add(Service(1, "Logo design"), null);

        Assert.Equal(new[] { 1, 2 }, RankedIds(ranker));
    }

    [Fact]
    public void Keyword_only_search_prefers_title_then_category_then_description()
    {
        var ranker = new SearchRanker("graphic design", null);
        ranker.Add(Service(1, "Custom graphic design"), null);
        ranker.Add(Service(2, "Branding", category: "Graphic Design"), null);
        ranker.Add(Service(3, "Design a graphic"), null);
        ranker.Add(Service(4, "Branding", "Graphic design"), null);

        // Equal title coverage ties by descending ID. Category earns 0.75 and description 0.5.
        Assert.Equal(new[] { 3, 1, 2, 4 }, RankedIds(ranker));
    }

    [Fact]
    public void Coverage_counts_distinct_terms_after_removing_stop_words()
    {
        var ranker = new SearchRanker("I need shop shop online bakery", null);
        ranker.Add(Service(1, "Online bakery"), null);
        ranker.Add(Service(2, "Shop"), null);

        Assert.Equal(new[] { 1, 2 }, RankedIds(ranker));
    }

    [Theory]
    [InlineData("dev", "Development", true)]
    [InlineData("de", "Development", false)]
    [InlineData("UI", "UI consulting", true)]
    [InlineData("desgin", "Design", false)]
    [InlineData("C#", "C++ lessons", false)]
    [InlineData("ASP.NET", "ASP.NET tutoring", true)]
    public void Keyword_matching_respects_term_boundaries(string query, string title, bool expected)
    {
        var ranker = new SearchRanker(query, null);
        ranker.Add(Service(1, title), null);

        Assert.Equal(expected, ranker.Results().Any());
    }

    [Fact]
    public void Semantic_only_matches_include_the_cutoff_and_exclude_invalid_vectors()
    {
        var ranker = new SearchRanker("headshots", UnitVector(1));
        ranker.Add(Service(1, "Portraits"), Embedding(0.35f));
        ranker.Add(Service(2, "Team photos"), Embedding(0.349f));
        ranker.Add(Service(3, "Studio"), Embedding(float.NaN));
        ranker.Add(Service(4, "Prints"), new byte[4]);
        ranker.Add(Service(5, "Photos"), null);

        Assert.Equal(new[] { 1 }, RankedIds(ranker));
    }

    [Fact]
    public void Strong_semantics_beat_weaker_agreement_and_equal_scores_tie_by_id()
    {
        var ranker = new SearchRanker("shop", UnitVector(1));
        ranker.Add(Service(1, "Shop design"), null);
        ranker.Add(Service(2, "Storefront"), Embedding(1));
        ranker.Add(Service(3, "Checkout", "Online shop"), Embedding(0.8f));
        ranker.Add(Service(4, "Payments", "Shop integration"), Embedding(0.8f));

        // Scores by ID are 0.20, 0.80, 0.74 and 0.74.
        Assert.Equal(new[] { 2, 4, 3, 1 }, RankedIds(ranker));
    }

    [Theory]
    [InlineData(0.74f, 1)]
    [InlineData(0.75f, 1)]
    [InlineData(0.76f, 2)]
    public void Full_keyword_coverage_offsets_a_quarter_point_of_similarity(float similarity, int winner)
    {
        var ranker = new SearchRanker("shop", UnitVector(1));
        ranker.Add(Service(1, "Storefront"), Embedding(1));
        ranker.Add(Service(2, "Shop design"), Embedding(similarity));

        Assert.Equal(winner, RankedIds(ranker)[0]);
    }

    [Fact]
    public void Weak_keywords_refine_semantic_matches_but_do_not_qualify_alone()
    {
        var ranker = new SearchRanker("custom online shop development", UnitVector(1));
        ranker.Add(Service(1, "Shop"), Embedding(0.6f));
        ranker.Add(Service(2, "Storefront"), Embedding(0.6f));
        ranker.Add(Service(3, "Shop"), null);

        Assert.Equal(new[] { 1, 2 }, RankedIds(ranker));
    }

    [Fact]
    public void WordPress_performance_beats_a_less_similar_dashboard()
    {
        var ranker = new SearchRanker("Can someone speed up my WordPress site?", UnitVector(1));
        ranker.Add(Service(1, "Improve WordPress loading times"), Embedding(0.55f));
        ranker.Add(Service(2, "Speed up a React dashboard"), Embedding(0.51f));

        Assert.Equal(new[] { 1, 2 }, RankedIds(ranker));
    }
}
