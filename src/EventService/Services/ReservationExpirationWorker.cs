namespace EventService.Services;

public class ReservationExpirationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ReservationExpirationWorker> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var expiredCount = 0;

            try
            {
                using var scope = scopeFactory.CreateScope();
                var inventoryService = scope.ServiceProvider.GetRequiredService<InventoryService>();

                expiredCount = await inventoryService.ExpireBatchAsync(BatchSize, stoppingToken);

                if (expiredCount > 0)
                {
                    logger.LogInformation("Expired {Count} reservation(s).", expiredCount);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while expiring reservations.");
            }

            // If the batch was full, immediately drain the next batch before sleeping.
            if (expiredCount == BatchSize)
                continue;

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
