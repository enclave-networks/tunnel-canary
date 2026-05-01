using TunnelCanary.Data;
using TunnelCanary.Models;
using TunnelCanary.Services.Orchestrator;

namespace TunnelCanary.Workers;

public class CheckSchedulerService : BackgroundService
{
    private const int PauseBetweenChecksSeconds = 30;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JsonStateStore _store;
    private readonly Status _status;
    private readonly ILogger<CheckSchedulerService> _logger;
    private readonly Lock _ctsLock = new();
    private CancellationTokenSource? _cycleCts;

    public CheckSchedulerService(
        IServiceScopeFactory scopeFactory,
        JsonStateStore store,
        Status status,
        ILogger<CheckSchedulerService> logger)
    {
        _scopeFactory = scopeFactory;
        _store = store;
        _status = status;
        _logger = logger;
    }

    public void Kick()
    {
        lock (_ctsLock)
        {
            _cycleCts?.Cancel();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Check scheduler started");

        while (!stoppingToken.IsCancellationRequested)
        {
            var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            CancellationTokenSource? oldCts;
            lock (_ctsLock)
            {
                oldCts = _cycleCts;
                _cycleCts = cycleCts;
            }
            oldCts?.Dispose();

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var orchestrator = scope.ServiceProvider.GetRequiredService<CheckOrchestrator>();
                await orchestrator.ExecuteAsync(cycleCts.Token);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("Check interrupted — restarting");
                continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Check failed");
            }

            _status.IncrementCheckCount();

            try
            {
                for (var remaining = PauseBetweenChecksSeconds; remaining > 0; remaining--)
                {
                    _status.SetStatus(CheckStage.Paused, $"{remaining}s until next check");
                    await Task.Delay(TimeSpan.FromSeconds(1), cycleCts.Token);
                }
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("Pause interrupted — starting next check");
            }
        }
    }

    public override void Dispose()
    {
        lock (_ctsLock)
        {
            _cycleCts?.Dispose();
            _cycleCts = null;
        }
        base.Dispose();
    }
}
