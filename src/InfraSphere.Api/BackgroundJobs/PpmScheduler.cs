using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;

namespace InfraSphere.Api.BackgroundJobs;

/// <summary>
/// Raises planned maintenance on a timer.
/// </summary>
/// <remarks>
/// A scheduled job rather than a request-time calculation, as the module analysis asks:
/// nobody should have to open a page for due work to exist. Each run gets its own DI scope
/// — a fresh DbContext, no current user, global scope — and a failure is logged and the
/// next run tries again. Generation is idempotent, so a run that overlaps another
/// instance's, or repeats after a crash, raises nothing twice.
/// <para>
/// Running in the API process is enough for one instance. With several, turn it off on
/// all but one (<c>Maintenance:SchedulerEnabled</c>) or move it to a worker; the unique
/// index keeps either arrangement correct.
/// </para>
/// </remarks>
public sealed class PpmScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly MaintenanceOptions _options;
    private readonly ILogger<PpmScheduler> _logger;

    public PpmScheduler(IServiceScopeFactory scopes, MaintenanceOptions options, ILogger<PpmScheduler> logger)
    {
        _scopes = scopes;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.SchedulerEnabled)
        {
            _logger.LogInformation("Planned maintenance scheduler is disabled in this instance.");
            return;
        }

        var interval = _options.SchedulerInterval > TimeSpan.Zero ? _options.SchedulerInterval : TimeSpan.FromHours(1);
        using var timer = new PeriodicTimer(interval);

        // A first run shortly after start-up, so a restart does not leave due work waiting
        // an hour — but not instantly, while migrations and seeding may still be running.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var generator = scope.ServiceProvider.GetRequiredService<IPpmGenerator>();
            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

            var result = await generator.GenerateAsync(clock.UtcNow, SiteScope.Global, stoppingToken);

            if (result.WorkOrdersCreated > 0 || result.DueDatesSkipped > 0)
            {
                _logger.LogInformation(
                    "Planned maintenance: {Created} work orders raised from {Plans} plans; {Skipped} past due dates rolled over",
                    result.WorkOrdersCreated, result.PlansProcessed, result.DueDatesSkipped);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Planned maintenance generation failed; it will be retried on the next run");
        }
    }
}
