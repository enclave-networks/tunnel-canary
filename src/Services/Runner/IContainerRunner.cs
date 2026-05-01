namespace TunnelCanary.Services.Runner;

public interface IContainerRunner
{
    Task<RunResult> RunCheckAsync(List<string> excludedSystemIds, CancellationToken ct);
}
