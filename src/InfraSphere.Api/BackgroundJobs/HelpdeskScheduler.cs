using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Services;

namespace InfraSphere.Api.BackgroundJobs;

/// <summary>
/// Closes resolved tickets the requester has not reopened within
/// <c>Helpdesk:AutoCloseAfter</c>. Idempotent: a closed ticket is not resolved, so a run that
/// repeats closes nothing twice.
/// </summary>
public sealed class HelpdeskScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly HelpdeskOptions _options;
    private readonly ILogger<HelpdeskScheduler> _logger;

    public HelpdeskScheduler(IServiceScopeFactory scopes, HelpdeskOptions options, ILogger<HelpdeskScheduler> logger)
    {
        _scopes = scopes;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.SchedulerEnabled)
        {
            _logger.LogInformation("Helpdesk scheduler is disabled in this instance.");
            return;
        }

        var interval = _options.SchedulerInterval > TimeSpan.Zero ? _options.SchedulerInterval : TimeSpan.FromHours(1);
        using var timer = new PeriodicTimer(interval);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);

            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var housekeeping = scope.ServiceProvider.GetRequiredService<IHelpdeskHousekeeping>();
            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

            var closed = await housekeeping.CloseResolvedAsync(clock.UtcNow, stoppingToken);
            if (closed > 0)
            {
                _logger.LogInformation("Helpdesk: closed {Count} resolved requests past the auto-close window", closed);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Helpdesk housekeeping failed; it will be retried on the next run");
        }
    }
}
