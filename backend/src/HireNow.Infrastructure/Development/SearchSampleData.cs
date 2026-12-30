using System.Text.Json;
using HireNow.Domain;
using HireNow.Domain.Enums;
using HireNow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Development;

internal static class SearchSampleData
{
    private sealed record Offer(int Seller, string Category, string Title, string Description,
        long MinimumPrice, long MaximumPrice);

    public static async Task SeedAsync(HireNowDbContext db, CancellationToken cancellationToken)
    {
        // Retire only the two former sample catalogs. Orders and saves can still reference their listings.
        string[] legacySellers = Enumerable.Range(1, 12).Select(i => $"search-demo-{i:D2}")
            .Append("search-challenge-seller").ToArray();
        var retired = await db.Listings
            .Where(l => legacySellers.Contains(l.UserId) && l.Status == ListingStatus.Published)
            .ToListAsync(cancellationToken);
        foreach (Listing listing in retired)
        {
            listing.TryUnpublish();
        }

        using Stream data = typeof(SearchSampleData).Assembly.GetManifestResourceStream("HireNow.listings.json")
            ?? throw new InvalidOperationException("Search sample catalog is missing.");
        Offer[] offers = await JsonSerializer.DeserializeAsync<Offer[]>(data, cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Empty search sample catalog.");

        var categories = await db.Categories.ToDictionaryAsync(c => c.Name, cancellationToken);
        const string prefix = "marketplace-demo-";
        var profiles = (await db.Profiles.Where(p => p.UserId.StartsWith(prefix))
            .Select(p => p.UserId).ToListAsync(cancellationToken)).ToHashSet();
        var existing = (await db.Listings.Where(l => l.UserId.StartsWith(prefix))
            .Select(l => new { l.UserId, l.Title }).ToListAsync(cancellationToken)).ToHashSet();

        foreach (Offer offer in offers)
        {
            string userId = $"{prefix}{offer.Seller:D3}";
            if (profiles.Add(userId))
            {
                db.Profiles.Add(CreateProfile(userId, offer.Seller));
            }

            if (!existing.Add(new { UserId = userId, offer.Title }))
            {
                continue;
            }

            db.Listings.Add(new Listing
            {
                UserId = userId,
                Category = categories[offer.Category],
                Title = offer.Title,
                Description = offer.Description,
                MinimumPrice = offer.MinimumPrice,
                MaximumPrice = offer.MaximumPrice,
                Status = ListingStatus.Published
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Profile CreateProfile(string userId, int seller)
    {
        string[] firstNames = ["Anca", "Vlad", "Ioana", "Mihai", "Mara", "Stefan", "Diana", "Radu",
            "Elena", "Tudor", "Simona", "Victor", "Larisa", "Andrei", "Irina"];
        string[] lastNames = ["Dima", "Marin", "Rusu", "Munteanu", "Matei", "Stan", "Barbu", "Luca", "Popa", "Filip"];
        string[] cities = ["Cluj-Napoca", "Bucharest", "Iași", "Brașov", "Sibiu", "Oradea", "Timișoara"];
        return new Profile
        {
            UserId = userId,
            DisplayName = $"{firstNames[seller % firstNames.Length]} {lastNames[(seller / firstNames.Length) % lastNames.Length]}",
            Location = cities[seller % cities.Length]
        };
    }
}
