namespace Dega.Team.WebApp.Integrations.University;

/// <summary>Refreshes cached university news and events independently of visitors.</summary>
public sealed class DstuFeedRefreshService(IServiceScopeFactory scopeFactory, ILogger<DstuFeedRefreshService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var feed = scope.ServiceProvider.GetRequiredService<IDstuNewsService>();

                try
                {
                    var news = await feed.GetLatestNewsAsync();
                    logger.LogInformation("University news cache refreshed: {Count} announcements", news.Count);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { logger.LogWarning(ex, "University news refresh failed"); }

                try
                {
                    var events = await feed.GetUpcomingEventsAsync();
                    logger.LogInformation("University event calendar cache refreshed: {Count} events", events.Count);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { logger.LogWarning(ex, "University event calendar refresh failed"); }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "University feed refresh cycle failed"); }

            try { await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
