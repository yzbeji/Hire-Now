using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HireNow.Infrastructure.Search;

internal sealed class EmbeddingWorker(IServiceScopeFactory scopes, ILogger<EmbeddingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SynchronizeEmbeddingsAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Embedding sync failed. Retrying in {Seconds} seconds.", PollInterval.TotalSeconds);
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task SynchronizeEmbeddingsAsync(CancellationToken ct)
    {
        var lastListingId = 0;
        var updatedCount = 0;

        while (true)
        {
            // Each batch gets a fresh DbContext so tracked rows don't accumulate.
            await using var scope = scopes.CreateAsyncScope();
            var indexer = scope.ServiceProvider.GetRequiredService<ListingEmbeddingIndexer>();

            var batch = await indexer.ProcessBatchAsync(lastListingId, ct);

            updatedCount += batch.UpdatedCount;

            if (!batch.HasMoreListings)
            {
                break;
            }

            lastListingId = batch.LastListingId;
        }

        if (updatedCount > 0)
        {
            logger.LogInformation("Stored embeddings for {Count} listings.", updatedCount);
        }
    }
}
