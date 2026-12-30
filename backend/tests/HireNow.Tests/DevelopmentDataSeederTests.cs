using HireNow.Domain.Enums;
using HireNow.Infrastructure.Development;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace HireNow.Tests;

public class DevelopmentDataSeederTests : IDisposable
{
    private readonly TestApi _api = new();

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Seeds_one_sample_order_per_status_once()
    {
        await Seed();
        await Seed();

        var statuses = _api.Query(db => db.Orders.Select(order => order.Status).ToList());
        Assert.Equal(8, statuses.Count);
        Assert.All(Enum.GetValues<OrderStatus>(), status => Assert.Contains(status, statuses));

        // One completed order is paid out and one waits for its transfer.
        Assert.Equal(1, _api.Query(db => db.Orders.Count(o => o.Status == OrderStatus.Completed && o.StripeTransferId != null)));
        Assert.Equal(3, _api.Query(db => db.OrderDeliveries.Count()));
        Assert.Equal(3, _api.Query(db => db.ChatMessages.Count()));
    }

    private async Task Seed()
    {
        var seeder = new DevelopmentDataSeeder(_api.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DevelopmentDataSeeder>.Instance);
        await seeder.StartAsync(default);
        await seeder.ExecuteTask!;
    }
}
