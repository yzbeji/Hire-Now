using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Tests;

/// <summary>The admin dashboard's figures, checked against data seeded at known times and prices (HN-31).</summary>
public class StatisticsEndpointTests : IDisposable
{
    private readonly TestApi _api = new();
    private readonly HttpClient _admin;

    public StatisticsEndpointTests()
    {
        var now = DateTime.UtcNow;

        // 7 users: 3 sellers, 2 buyers, 1 admin and 1 who hasn't chosen a role.
        _api.Directory.Add("admin-1", AccountRoles.Admin, createdAt: now.AddDays(-200));
        _api.Directory.Add("seller-1", AccountRoles.Seller, createdAt: now.AddDays(-3));
        _api.Directory.Add("seller-2", AccountRoles.Seller, createdAt: now.AddDays(-10));
        _api.Directory.Add("seller-3", AccountRoles.Seller, createdAt: now.AddDays(-100));
        _api.Directory.Add("buyer-1", AccountRoles.Buyer, createdAt: now.AddDays(-1));
        _api.Directory.Add("buyer-2", AccountRoles.Buyer, createdAt: now.AddDays(-20));
        _api.Directory.Add("new-user", role: null, createdAt: now.AddDays(-40));

        _api.Query(db =>
        {
            var programming = db.Categories.Single(category => category.Name == "Programming");
            var tutoring = db.Categories.Single(category => category.Name == "Tutoring");
            var photography = db.Categories.Single(category => category.Name == "Photography");

            Listing NewListing(Category category, ListingStatus status, string seller = "seller-1") => new()
            {
                Title = "Service", Description = "A service.", Category = category, MinimumPrice = 10, MaximumPrice = 2000,
                Status = status, UserId = seller,
            };

            // Live: 2 in Programming and 1 in Tutoring. The draft, the hidden one and the suspended seller's don't count.
            var live = NewListing(programming, ListingStatus.Published);
            var hidden = NewListing(programming, ListingStatus.Published);
            hidden.TryHide("Spam", now);
            db.Listings.AddRange(
                live,
                NewListing(programming, ListingStatus.Published),
                NewListing(tutoring, ListingStatus.Published),
                NewListing(tutoring, ListingStatus.Draft),
                hidden,
                NewListing(photography, ListingStatus.Published, seller: "suspended-seller"));
            db.UserSuspensions.Add(new UserSuspension { UserId = "suspended-seller", SuspendedAt = now, SuspendedBy = "admin-1" });

            void AddOrder(OrderStatus status, int createdDaysAgo, long? price = null, int? completedDaysAgo = null)
            {
                var order = new Order
                {
                    Listing = live, BuyerId = "buyer-1", SellerId = "seller-1", Requirements = "Please help.",
                    Status = status, FinalPrice = price, CreatedAt = now.AddDays(-createdDaysAgo),
                };
                db.Orders.Add(order);
                if (completedDaysAgo is { } daysAgo)
                {
                    db.OrderStatusHistory.Add(new OrderStatusHistory
                    {
                        Order = order, Status = OrderStatus.Completed, ChangedAt = now.AddDays(-daysAgo), ChangedBy = "buyer-1",
                    });
                }
            }

            AddOrder(OrderStatus.Requested, createdDaysAgo: 1);
            AddOrder(OrderStatus.Paid, createdDaysAgo: 3, price: 500);
            AddOrder(OrderStatus.Completed, createdDaysAgo: 12, price: 155, completedDaysAgo: 5);
            AddOrder(OrderStatus.Completed, createdDaysAgo: 50, price: 333, completedDaysAgo: 20);
            AddOrder(OrderStatus.Completed, createdDaysAgo: 120, price: 1000, completedDaysAgo: 95);
            AddOrder(OrderStatus.Cancelled, createdDaysAgo: 40);

            return db.SaveChanges();
        });

        _admin = _api.ClientFor("admin-1", AccountRoles.Admin);
    }

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_last_30_days_match_the_seeded_data()
    {
        var stats = await Get(30);

        Assert.Equal(7, stats.TotalUsers);
        Assert.Equal(new UsersByRoleDto(Sellers: 3, Buyers: 2, Admins: 1, WithoutRole: 1), stats.UsersByRole);
        Assert.Equal(4, stats.NewSignUps);
        Assert.Equal([new("Programming", 2), new("Tutoring", 1)], stats.PublishedServicesByCategory);
        Assert.Equal(1, stats.OrdersByStatus["Requested"]);
        Assert.Equal(1, stats.OrdersByStatus["Paid"]);
        Assert.Equal(1, stats.OrdersByStatus["Completed"]);
        Assert.Equal(0, stats.OrdersByStatus["Cancelled"]);
        Assert.Equal(Enum.GetNames<OrderStatus>().Order(), stats.OrdersByStatus.Keys.Order());
        // Completed in the period: 155 and 333 lei. The 10% fee is 15.50 + 33.30 lei.
        Assert.Equal(2, stats.CompletedOrders);
        Assert.Equal(488, stats.CompletedOrdersValue);
        Assert.Equal(48.80m, stats.PlatformFees);
    }

    [Fact]
    public async Task The_last_7_days_count_only_that_week()
    {
        var stats = await Get(7);

        Assert.Equal(7, stats.TotalUsers);
        Assert.Equal(2, stats.NewSignUps);
        Assert.Equal(1, stats.OrdersByStatus["Requested"]);
        Assert.Equal(1, stats.OrdersByStatus["Paid"]);
        Assert.Equal(0, stats.OrdersByStatus["Completed"]);
        Assert.Equal(1, stats.CompletedOrders);
        Assert.Equal(155, stats.CompletedOrdersValue);
        Assert.Equal(15.50m, stats.PlatformFees);
    }

    [Fact]
    public async Task The_last_90_days_leave_out_older_orders()
    {
        var stats = await Get(90);

        Assert.Equal(5, stats.NewSignUps);
        Assert.Equal(2, stats.OrdersByStatus["Completed"]);
        Assert.Equal(1, stats.OrdersByStatus["Cancelled"]);
        // The 1,000 lei order was completed 95 days ago.
        Assert.Equal(2, stats.CompletedOrders);
        Assert.Equal(488, stats.CompletedOrdersValue);
    }

    [Theory]
    [InlineData(7, "day", 7, 2, 2)]
    [InlineData(30, "week", 5, 4, 3)]
    [InlineData(90, "week", 13, 5, 5)]
    public async Task The_trend_covers_the_whole_period(int days, string interval, int points, int signUps, int orders)
    {
        var stats = await Get(days);

        Assert.Equal(interval, stats.TrendInterval);
        Assert.Equal(points, stats.Trend.Length);
        Assert.Equal(stats.From, stats.Trend[0].Start);
        Assert.True(stats.Trend.Zip(stats.Trend.Skip(1)).All(pair => pair.First.Start < pair.Second.Start));
        Assert.Equal(signUps, stats.Trend.Sum(point => point.SignUps));
        Assert.Equal(orders, stats.Trend.Sum(point => point.Orders));
    }

    [Fact]
    public async Task The_trend_puts_each_event_in_its_week()
    {
        var stats = await Get(30);

        // Weeks start 30, 23, 16, 9 and 2 days ago. Sign-ups were 1, 3, 10 and 20 days ago; orders 1, 3 and 12 days ago.
        Assert.Equal([0, 1, 1, 1, 1], stats.Trend.Select(point => point.SignUps));
        Assert.Equal([0, 0, 1, 1, 1], stats.Trend.Select(point => point.Orders));
    }

    [Fact]
    public async Task The_period_defaults_to_30_days_and_only_7_30_or_90_are_accepted()
    {
        Assert.Equal(30, (await _admin.GetFromJsonAsync<StatisticsDto>("/admin/statistics"))!.Days);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/statistics?days=14")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/statistics?days=0")).StatusCode);
    }

    private async Task<StatisticsDto> Get(int days) =>
        (await _admin.GetFromJsonAsync<StatisticsDto>($"/admin/statistics?days={days}"))!;

    private sealed record UsersByRoleDto(int Sellers, int Buyers, int Admins, int WithoutRole);
    private sealed record CategoryDto(string Category, int Count);
    private sealed record TrendDto(DateTime Start, int SignUps, int Orders);
    private sealed record StatisticsDto(
        int Days,
        DateTime From,
        DateTime To,
        int TotalUsers,
        UsersByRoleDto UsersByRole,
        int NewSignUps,
        CategoryDto[] PublishedServicesByCategory,
        Dictionary<string, int> OrdersByStatus,
        int CompletedOrders,
        long CompletedOrdersValue,
        decimal PlatformFees,
        string TrendInterval,
        TrendDto[] Trend);
}
