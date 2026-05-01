using TunnelCanary.Models;

namespace TunnelCanary.Services.Runner;

public class RunResult
{
    public EnclaveStatus? Status { get; set; }
    public string? RawStatusJson { get; set; }
    public string? Error { get; set; }
    public List<CheckFinding> FlapFindings { get; set; } = [];
}
