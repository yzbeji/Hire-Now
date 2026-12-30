using HireNow.Application.Orders;
using HireNow.Domain;
using HireNow.Domain.Enums;
using HireNow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HireNow.Infrastructure.Development;

/// <summary>
/// Gives the realm's test users (seller, buyer) profiles, listings, a chat and orders in every status,
/// so the whole app has data to walk through. Runs in Development only, and each part is added only once.
/// </summary>
public sealed class DevelopmentDataSeeder(IServiceScopeFactory scopes, ILogger<DevelopmentDataSeeder> logger) : BackgroundService
{
    // The fixed ids of the test users in keycloak/hirenow-realm.json.
    internal const string SellerId = "5e11e400-0000-4000-8000-000000000001";
    internal const string BuyerId = "b0b0b0b0-0000-4000-8000-000000000002";

    // A seller who exists only in this sample data, so search has more than one provider to show.
    internal const string OtherSellerId = "sample-seller-rita";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await SeedAsync(stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Sample data wasn't seeded.");
        }
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HireNowDbContext>();
        const string sellerId = SellerId;

        // shortcut: made-up connected accounts let the sample sellers accept requests without Stripe set up.
        // Transfers to them (HN-22) fail and show "Payout pending", so onboard a newly registered seller to try real payouts.
        foreach (var userId in new[] { SellerId, OtherSellerId })
        {
            if (!await db.PayoutAccounts.AnyAsync(a => a.UserId == userId, cancellationToken))
            {
                db.PayoutAccounts.Add(new PayoutAccount { UserId = userId, StripeAccountId = $"acct_sample_{userId}", Status = PayoutStatus.Active });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        if (await db.Listings.AnyAsync(l => l.UserId == sellerId, cancellationToken))
        {
            logger.LogInformation("Sample listings are already there.");
        }
        else
        {
            await SeedListingsAsync(db, cancellationToken);
        }

        await SearchSampleData.SeedAsync(db, cancellationToken);

        // A separate step, so databases seeded before orders existed get them too.
        if (await db.Orders.AnyAsync(o => o.BuyerId == BuyerId, cancellationToken))
        {
            logger.LogInformation("Sample orders are already there.");
            return;
        }

        await SeedOrdersAsync(db, cancellationToken);
    }

    private async Task SeedListingsAsync(HireNowDbContext db, CancellationToken cancellationToken)
    {
        const string sellerId = SellerId;

        var categories = await db.Categories.ToDictionaryAsync(c => c.Name, cancellationToken);

        AddProfileIfMissing(db, sellerId, "Sam Seller", "Freelance designer and developer. I build small business websites and brand identities, usually within two weeks.", "Cluj-Napoca");
        AddProfileIfMissing(db, OtherSellerId, "Rita Pop", "Maths and physics tutor with eight years of experience preparing students for the baccalaureate.", "Iași");
        AddProfileIfMissing(db, BuyerId, "Bo Buyer", "Running a small bakery and looking for help with the website and marketing.", "Bucharest");

        db.Listings.AddRange(
            NewListing(sellerId, categories["Graphic Design"], ListingStatus.Published, 150, 600,
                "Logo and brand identity",
                "A logo, colour palette and type pairing for your business.\n\n- Three initial concepts\n- Two rounds of changes\n- Files for print and web"),
            NewListing(sellerId, categories["Programming"], ListingStatus.Published, 400, 2500,
                "Website for a small business",
                "A fast, mobile-friendly website with up to 6 pages, a contact form and basic SEO. I can also connect a booking or shop system."),
            NewListing(sellerId, categories["Consulting"], ListingStatus.Published, 50, 200,
                "One-hour website review",
                "I go through your website on a call and send a written list of fixes for speed, accessibility and search ranking."),
            NewListing(sellerId, categories["Photography"], ListingStatus.Unpublished, 200, 800,
                "Product photography",
                "Clean product photos on a white or styled background. Paused while my studio is being renovated."),
            NewListing(sellerId, categories["Programming"], ListingStatus.Draft, 300, 1500,
                "Mobile app prototype",
                "A clickable prototype of your app idea, ready to show to investors or test with users."),
            NewListing(OtherSellerId, categories["Tutoring"], ListingStatus.Published, 60, 120,
                "Maths tutoring for the baccalaureate",
                "Weekly one-to-one lessons online or in person, with practice papers and progress notes after each session."),
            NewListing(OtherSellerId, categories["Tutoring"], ListingStatus.Published, 60, 120,
                "Physics tutoring for high school",
                "Help with homework, lab reports and exam preparation for grades 9 to 12."),
            NewListing(OtherSellerId, categories["Home Repairs"], ListingStatus.Published, 80, 400,
                "Small home repairs",
                "Shelves, curtain rails, leaking taps and furniture assembly. Tools included."));

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded sample profiles and listings for the 'seller' and 'buyer' users.");
    }

    /// <summary>
    /// One order per step of the order state machine, between the 'buyer' user and the two sample sellers.
    /// Payment details are made up: nothing here exists in Stripe, so no real money is involved.
    /// </summary>
    private async Task SeedOrdersAsync(HireNowDbContext db, CancellationToken cancellationToken)
    {
        // The first listing with each title, in case someone renamed or copied a sample listing while testing.
        var listings = (await db.Listings.Where(l => l.UserId == SellerId || l.UserId == OtherSellerId)
                .OrderBy(l => l.Id).ToListAsync(cancellationToken))
            .GroupBy(l => l.Title).ToDictionary(group => group.Key, group => group.First());
        string[] needed =
        [
            "Website for a small business", "Logo and brand identity", "One-hour website review", "Product photography",
            "Maths tutoring for the baccalaureate", "Physics tutoring for high school", "Small home repairs",
        ];
        if (needed.FirstOrDefault(title => !listings.ContainsKey(title)) is { } missing)
        {
            logger.LogInformation("Sample orders skipped: the sample listing '{Title}' is missing.", missing);
            return;
        }

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);

        // Requested: the seller can accept it (with a price and a date) or decline it.
        var requested = NewOrder(listings["Website for a small business"], now.AddHours(-3),
            "I need a website for my bakery: home, menu, about us and a contact form. Around 5 pages.", budget: 1500);
        AddWithHistory(db, requested, (OrderStatus.Requested, now.AddHours(-3), BuyerId));

        // Accepted: the buyer sees "Pay now". Paying needs Stripe test keys, see docs/STRIPE.md.
        var accepted = NewOrder(listings["Logo and brand identity"], now.AddDays(-2),
            "A logo for my bakery, warm colours, something that works on the shop sign and on Instagram.", budget: 400);
        Accept(accepted, 350, today.AddDays(12));
        AddWithHistory(db, accepted, (OrderStatus.Requested, now.AddDays(-2), BuyerId),
            (OrderStatus.Accepted, now.AddDays(-1), SellerId));

        // Paid, with the money held by HireNow: the seller can mark it as delivered.
        var paid = NewOrder(listings["One-hour website review"], now.AddDays(-5),
            "Please review bakery-bo.ro, it loads slowly on phones.");
        Accept(paid, 150, today.AddDays(3));
        Pay(paid, "review");
        AddWithHistory(db, paid, (OrderStatus.Requested, now.AddDays(-5), BuyerId),
            (OrderStatus.Accepted, now.AddDays(-4), SellerId), (OrderStatus.Paid, now.AddDays(-4).AddHours(1), "stripe"));

        // Delivered with a link and a file: the buyer can download the proof and approve it.
        var delivered = NewOrder(listings["Maths tutoring for the baccalaureate"], now.AddDays(-12),
            "Four lessons for my son before the mock exam, focusing on functions and integrals.", seller: OtherSellerId);
        Accept(delivered, 400, today.AddDays(-1));
        Pay(delivered, "tutoring");
        AddWithHistory(db, delivered, (OrderStatus.Requested, now.AddDays(-12), BuyerId),
            (OrderStatus.Accepted, now.AddDays(-11), OtherSellerId), (OrderStatus.Paid, now.AddDays(-11).AddHours(2), "stripe"),
            (OrderStatus.Delivered, now.AddDays(-1), OtherSellerId));
        var report = System.Text.Encoding.UTF8.GetBytes(
            "Progress report (sample data)\n\nLesson 1: functions, good.\nLesson 2: limits, needs practice.\n" +
            "Lesson 3: derivatives, good.\nLesson 4: integrals, very good.\n");
        db.OrderDeliveries.Add(new OrderDelivery
        {
            Order = delivered,
            Message = "All four lessons are done. The notes are in the shared folder, and the attached file is my progress report.",
            Link = "https://example.com/hirenow-sample/tutoring-notes",
            FileName = "progress-report.txt",
            FileContentType = "text/plain",
            FileContent = report,
            FileSize = report.LongLength,
            DeliveredAt = now.AddDays(-1),
        });

        // Completed, and the seller has been paid.
        var completed = NewOrder(listings["Small home repairs"], now.AddDays(-20),
            "Mount three shelves and fix a leaking tap in the kitchen.", seller: OtherSellerId);
        Accept(completed, 200, today.AddDays(-15));
        Pay(completed, "repairs");
        completed.StripeTransferId = "tr_sample_repairs";
        AddWithHistory(db, completed, (OrderStatus.Requested, now.AddDays(-20), BuyerId),
            (OrderStatus.Accepted, now.AddDays(-19), OtherSellerId), (OrderStatus.Paid, now.AddDays(-19).AddHours(1), "stripe"),
            (OrderStatus.Delivered, now.AddDays(-16), OtherSellerId), (OrderStatus.Completed, now.AddDays(-15), BuyerId));
        db.OrderDeliveries.Add(new OrderDelivery
        {
            Order = completed,
            Message = "Shelves are up and the tap is fixed. Photos of the finished work are in the link.",
            Link = "https://example.com/hirenow-sample/repair-photos",
            DeliveredAt = now.AddDays(-16),
        });

        // Completed automatically after 3 days, but the transfer to the seller hasn't gone through: "Payout pending".
        var payoutPending = NewOrder(listings["Physics tutoring for high school"], now.AddDays(-9),
            "Help with a physics lab report on pendulums.", seller: OtherSellerId);
        Accept(payoutPending, 120, today.AddDays(-6));
        Pay(payoutPending, "physics");
        AddWithHistory(db, payoutPending, (OrderStatus.Requested, now.AddDays(-9), BuyerId),
            (OrderStatus.Accepted, now.AddDays(-9).AddHours(4), OtherSellerId), (OrderStatus.Paid, now.AddDays(-8), "stripe"),
            (OrderStatus.Delivered, now.AddDays(-6), OtherSellerId), (OrderStatus.Completed, now.AddDays(-3), "system"));
        db.OrderDeliveries.Add(new OrderDelivery
        {
            Order = payoutPending,
            Message = "The lab report is reviewed, with comments on the graphs and the error analysis.",
            Link = "https://example.com/hirenow-sample/lab-report",
            DeliveredAt = now.AddDays(-6),
        });

        // Two orders that ended early.
        // The declined order has a listing of its own. The cancelled one shares the website listing with the open
        // request, which shows that a buyer can ask again after withdrawing.
        var declined = NewOrder(listings["Product photography"], now.AddDays(-30),
            "Photos of 20 cakes for our new menu.", budget: 300);
        declined.DeclineReason = "Sorry, my studio is being renovated this month, so I can't take photo jobs right now.";
        AddWithHistory(db, declined, (OrderStatus.Requested, now.AddDays(-30), BuyerId),
            (OrderStatus.Declined, now.AddDays(-29), SellerId));

        var cancelled = NewOrder(listings["Website for a small business"], now.AddDays(-25),
            "A one-page website for a food truck. (Withdrawn: a friend built it in the end.)");
        AddWithHistory(db, cancelled, (OrderStatus.Requested, now.AddDays(-25), BuyerId),
            (OrderStatus.Cancelled, now.AddDays(-24), BuyerId));

        // A conversation, so the chat isn't empty.
        var conversation = new Conversation { Id = Guid.NewGuid(), BuyerId = BuyerId, SellerId = SellerId, CreatedAt = now.AddDays(-2) };
        db.Conversations.Add(conversation);
        db.ChatMessages.AddRange(
            NewMessage(conversation, BuyerId, "Hi Sam! Could the logo also work in black and white for receipts?", now.AddDays(-2), read: true),
            NewMessage(conversation, SellerId, "Hi Bo, yes. I always deliver a one-colour version too.", now.AddDays(-2).AddMinutes(20), read: true),
            NewMessage(conversation, SellerId, "I've accepted the request. You can pay whenever you're ready and I'll start.", now.AddDays(-1), read: false));

        db.Notifications.AddRange(
            NewNotification(SellerId, "NewRequest", "New service request", requested, now.AddHours(-3)),
            NewNotification(BuyerId, "RequestAccepted", "Your request was accepted", accepted, now.AddDays(-1)),
            NewNotification(BuyerId, "OrderDelivered", "Your order was delivered", delivered, now.AddDays(-1)));

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded sample orders in every status, a conversation and notifications.");
    }

    private static Order NewOrder(Listing listing, DateTime createdAt, string requirements, decimal? budget = null,
                                  string seller = SellerId) => new()
    {
        Listing = listing,
        BuyerId = BuyerId,
        SellerId = seller,
        Requirements = requirements,
        Budget = budget,
        CreatedAt = createdAt,
    };

    private static void Accept(Order order, long price, DateOnly deliveryDate)
    {
        order.FinalPrice = price;
        order.DeliveryDate = deliveryDate;
    }

    // Made-up Stripe ids: nothing was really charged.
    private static void Pay(Order order, string name)
    {
        order.StripeCheckoutSessionId = $"cs_sample_{name}";
        order.StripePaymentIntentId = $"pi_sample_{name}";
    }

    // Adds the order with its status history. The last step is the order's current status.
    private static void AddWithHistory(HireNowDbContext db, Order order, params (OrderStatus Status, DateTime At, string By)[] steps)
    {
        // Sample orders follow the same state machine as real ones.
        for (var i = 1; i < steps.Length; i++)
        {
            if (!OrderTransitions.IsAllowed(steps[i - 1].Status, steps[i].Status))
            {
                throw new InvalidOperationException($"Sample order can't go from {steps[i - 1].Status} to {steps[i].Status}.");
            }
        }

        order.Status = steps[^1].Status;
        db.Orders.Add(order);
        foreach (var (status, at, by) in steps)
        {
            db.OrderStatusHistory.Add(new OrderStatusHistory { Order = order, Status = status, ChangedAt = at, ChangedBy = by });
        }
    }

    private static ChatMessage NewMessage(Conversation conversation, string senderId, string content, DateTime sentAt, bool read) => new()
    {
        Id = Guid.NewGuid(),
        Conversation = conversation,
        SenderId = senderId,
        Content = content,
        SentAt = sentAt,
        ReadAt = read ? sentAt.AddMinutes(5) : null,
    };

    private static Notification NewNotification(string recipientId, string type, string title, Order order, DateTime createdAt) => new()
    {
        RecipientUserId = recipientId,
        Type = type,
        Title = title,
        Body = order.Listing!.Title,
        Order = order,
        CreatedAt = createdAt,
    };

    private static void AddProfileIfMissing(HireNowDbContext db, string userId, string displayName, string bio, string location)
    {
        if (db.Profiles.Any(p => p.UserId == userId))
        {
            return;
        }

        db.Profiles.Add(new Profile
        {
            UserId = userId,
            DisplayName = displayName,
            Bio = bio,
            Location = location,
            ProfilePhoto = string.Empty,
        });
    }

    private static Listing NewListing(string userId, Category category, ListingStatus status, long minimumPrice, long maximumPrice, string title, string description) => new()
    {
        UserId = userId,
        Category = category,
        Status = status,
        MinimumPrice = minimumPrice,
        MaximumPrice = maximumPrice,
        Title = title,
        Description = description,
    };
}
