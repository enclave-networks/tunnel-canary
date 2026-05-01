using TunnelCanary.Models;

namespace TunnelCanary.Services.Checker;

public interface IHealthChecker
{
    CheckResult Evaluate(EnclaveStatus? status, string? rawJson, string? runnerError, List<string> excludedSystemIds);
}
