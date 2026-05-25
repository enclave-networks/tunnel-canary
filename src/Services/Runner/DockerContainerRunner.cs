using System.Diagnostics;
using System.Text.Json;
using Docker.DotNet;
using Docker.DotNet.Models;
using TunnelCanary.Models;

namespace TunnelCanary.Services.Runner;

public class DockerContainerRunner : IContainerRunner
{
    internal const string ContainerName = "enclave-probe";

    private const int MonitoringDurationSeconds = 45;
    private const int PollIntervalSeconds = 1;

    private readonly DockerClient _docker;
    private readonly Status _status;
    private readonly ILogger<DockerContainerRunner> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public DockerContainerRunner(
        DockerClient docker,
        Status status,
        ILogger<DockerContainerRunner> logger)
    {
        _docker = docker;
        _status = status;
        _logger = logger;
    }

    public async Task<RunResult> RunCheckAsync(List<string> excludedSystemIds, CancellationToken ct)
    {
        var result = new RunResult();
        var excluded = excludedSystemIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var containerStarted = false;

        try
        {
            _status.SetStatus(CheckStage.Starting, "Launching network container");

            if (!await StartContainerAsync(ct))
            {
                result.Error = $"Network container '{ContainerName}' failed to start — check it exists in Docker";
                _logger.LogWarning("{Error}", result.Error);
                _status.SetStatus(CheckStage.Idle, result.Error);
                return result;
            }

            containerStarted = true;

            _status.SetStatus(CheckStage.WaitingForContainer, "Waiting for network container to respond");

            var waitError = await WaitForDiscoveryServiceAsync(ct);
            if (waitError != null)
            {
                result.Error = waitError;
                _logger.LogWarning("{Error}", result.Error);
                _status.SetStatus(CheckStage.Idle, result.Error);
                return result;
            }

            // Monitoring loop: watches peers connect and detects flaps in one pass.
            // Runs for MonitoringDurationSeconds after the Discovery Service connects.
            var monitorStart = Stopwatch.GetTimestamp();
            var monitorDuration = TimeSpan.FromSeconds(MonitoringDurationSeconds);
            EnclaveStatus? enclaveStatus = null;
            string? rawJson = null;
            var previousTunnelState = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            _status.SetStatus(CheckStage.Monitoring, "Polling for connections");

            while (Stopwatch.GetElapsedTime(monitorStart) < monitorDuration && !ct.IsCancellationRequested)
            {
                var (polledStatus, polledJson, pollError) = await PollStatusAsync(excluded, ct);

                if (pollError != null)
                {
                    result.Error = pollError;
                    _status.SetStatus(CheckStage.Idle, result.Error);
                    return result;
                }

                if (polledStatus != null)
                {
                    enclaveStatus = polledStatus;
                    rawJson = polledJson;

                    var connected = CountConnected(enclaveStatus, excluded);
                    var monitored = CountMonitored(enclaveStatus, excluded);
                    var remaining = (int)(monitorDuration - Stopwatch.GetElapsedTime(monitorStart)).TotalSeconds;
                    _status.SetStatus(CheckStage.Monitoring, $"{connected}/{monitored} up — {remaining}s remaining");

                    var currentState = CaptureTunnelState(enclaveStatus, excluded);
                    DetectFlaps(previousTunnelState, currentState, enclaveStatus, result);
                    previousTunnelState = currentState;
                }

                await Task.Delay(TimeSpan.FromSeconds(PollIntervalSeconds), ct);
            }

            if (enclaveStatus == null)
            {
                result.Error = "Network container did not return status within the monitoring window";
                _status.SetStatus(CheckStage.Idle, result.Error);
                return result;
            }

            result.Status = enclaveStatus;
            result.RawStatusJson = rawJson;
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException ex) when (
            ex.InnerException is
                System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.AccessDenied } or
                UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Cannot reach Docker daemon — check DOCKER_GID matches the host's docker group (see docker-compose.yml)");
            result.Error = "Docker daemon access denied — check socket permissions";
            _status.SetStatus(CheckStage.Idle, result.Error);
            return result;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Check failed");
            result.Error = $"Docker daemon unreachable — {ex.Message}";
            _status.SetStatus(CheckStage.Idle, result.Error);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Check failed");
            result.Error = $"Check failed — {ex.Message}";
            _status.SetStatus(CheckStage.Idle, result.Error);
            return result;
        }
        finally
        {
            if (containerStarted)
            {
                _status.SetStatus(CheckStage.Stopping, "Shutting down network container");
                try
                {
                    await StopContainerAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to stop network container");
                }
            }
        }
    }

    private async Task<(EnclaveStatus? Status, string? RawJson, string? Error)> PollStatusAsync(
        HashSet<string> excluded, CancellationToken ct)
    {
        var (json, error) = await ExecStatusAsync(ct);
        if (error != null)
        {
            _logger.LogWarning("Status poll failed: {Error}", error);
            return (null, null, error);
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            _logger.LogWarning("Status poll returned empty response from exec");
            return (null, null, null);
        }

        var (status, deserializeError) = DeserializeStatus(json);
        if (status == null)
        {
            _logger.LogWarning("Failed to deserialize enclave status JSON: {Error}. Raw response: {Json}",
                deserializeError ?? "returned null", json);
            return (null, json, null);
        }

        UpdatePeers(status, excluded);
        return (status, json, null);
    }

    private void UpdatePeers(EnclaveStatus status, HashSet<string> excluded)
    {
        _status.Peers = (status.Peers ?? []).Select(p => new Models.Peer
        {
            Name = p.Description ?? string.Empty,
            SystemId = p.Name,
            Type = p.Type ?? "Unknown",
            Connected = p.Tunnel != null,
            State = ResolvePeerState(p),
            Endpoint = p.Tunnel?.ProtocolEndPoint,
            Relayed = p.Tunnel?.Type == TunnelType.Relayed,
            RoundTripTime = p.RoundTripTime,
            Excluded = excluded.Contains(p.Name) || p.IsAdministrativelyDown
        })
        .OrderByDescending(p => p.Type == "DiscoveryService")
        .ThenBy(p => p.Excluded)
        .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();
    }

    // Returns a human-readable state string rendered directly in the frontend peer table.
    // Intentionally not an enum — the values are only consumed by the browser UI as display text.
    private static string ResolvePeerState(StatusPeer p)
    {
        if (p.Tunnel != null)
        {
            return "Connected";
        }

        if (p.SubscriptionState is "Pending" or "Subscribing")
        {
            return "Subscribing";
        }

        if (p.Candidates is { Length: > 0 })
        {
            return "Connecting";
        }

        return "Disconnected";
    }

    private static void DetectFlaps(
        Dictionary<string, string?> previousState,
        Dictionary<string, string?> currentState,
        EnclaveStatus enclaveStatus,
        RunResult result)
    {
        if (previousState.Count == 0) return;

        var allPeerNames = new HashSet<string>(previousState.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var key in currentState.Keys)
            allPeerNames.Add(key);

        foreach (var systemId in allPeerNames)
        {
            previousState.TryGetValue(systemId, out var previousEndpoint);
            currentState.TryGetValue(systemId, out var currentEndpoint);
            var wasPresent = previousState.ContainsKey(systemId);
            var wasConnected = previousEndpoint != null;
            var isConnected = currentEndpoint != null;
            var peer = enclaveStatus.Peers?.FirstOrDefault(p => p.Name.Equals(systemId, StringComparison.OrdinalIgnoreCase));
            var label = peer?.Label ?? systemId;

            if (wasPresent && wasConnected && !isConnected)
            {
                result.FlapFindings.Add(new CheckFinding
                {
                    Severity = CheckSeverity.Warning,
                    Message = $"{label} tunnel dropped during monitoring — was connected via {previousEndpoint}",
                    PeerName = systemId,
                    Timestamp = DateTime.UtcNow
                });
            }
            else if (wasPresent && !wasConnected && isConnected)
            {
                result.FlapFindings.Add(new CheckFinding
                {
                    Severity = CheckSeverity.Info,
                    Message = $"{label} tunnel restored after flap — now connected via {currentEndpoint}",
                    PeerName = systemId,
                    Timestamp = DateTime.UtcNow
                });
            }
        }
    }

    private static Dictionary<string, string?> CaptureTunnelState(EnclaveStatus status, HashSet<string> excluded)
    {
        return (status.Peers ?? [])
            .Where(p => !excluded.Contains(p.Name) && !p.IsAdministrativelyDown)
            .ToDictionary(p => p.Name, p => FormatTunnelEndpoint(p.Tunnel), StringComparer.OrdinalIgnoreCase);
    }

    private static string? FormatTunnelEndpoint(StatusPeerTunnel? tunnel)
    {
        if (tunnel == null) return null;
        var endpoint = tunnel.ProtocolEndPoint ?? "unknown";
        return tunnel.Type == TunnelType.Relayed ? $"{endpoint} [R]" : endpoint;
    }

    private static int CountConnected(EnclaveStatus status, HashSet<string> excluded) =>
        GetMonitoredPeers(status, excluded).Count(p => p.Tunnel != null);

    private static int CountMonitored(EnclaveStatus status, HashSet<string> excluded) =>
        GetMonitoredPeers(status, excluded).Count;

    private static List<StatusPeer> GetMonitoredPeers(EnclaveStatus status, HashSet<string> excluded) =>
        (status.Peers ?? [])
            .Where(p => !excluded.Contains(p.Name) && !p.IsAdministrativelyDown)
            .ToList();

    // The SDK runs a STUN query (3s timeout per server, 500ms between servers, 6 servers)
    // before attempting the discovery service connection. If UDP is lossy, STUN can block
    // the discovery pathway for up to ~20s before the DS connection is even attempted.
    // The waitfor timeout must accommodate this.
    private async Task<string?> WaitForDiscoveryServiceAsync(CancellationToken ct)
    {
        try
        {
            var exec = await _docker.Exec.ExecCreateContainerAsync(ContainerName, new ContainerExecCreateParameters
            {
                Cmd = ["enclave", "waitfor", "discover.enclave.io", "-t", "30"],
                AttachStdout = true,
                AttachStderr = true
            }, ct);

            using var stream = await _docker.Exec.StartAndAttachContainerExecAsync(exec.ID, false, ct);
            var (_, stderr) = await stream.ReadOutputToEndAsync(ct);

            var inspect = await _docker.Exec.InspectContainerExecAsync(exec.ID, ct);
            if (inspect.ExitCode != 0)
            {
                return $"Discovery service not reachable within timeout: {stderr}".TrimEnd();
            }

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Failed to wait for discovery service: {ExtractDockerMessage(ex.Message)}";
        }
    }

    private async Task<bool> StartContainerAsync(CancellationToken ct)
    {
        try
        {
            await _docker.Containers.StartContainerAsync(ContainerName, new ContainerStartParameters(), ct);
            return true;
        }
        catch (DockerContainerNotFoundException)
        {
            _logger.LogError("Network container '{Container}' not found in Docker", ContainerName);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "StartContainerAsync threw for '{Container}'", ContainerName);
            return false;
        }
    }

    private async Task StopContainerAsync(CancellationToken ct)
    {
        try
        {
            await _docker.Containers.StopContainerAsync(ContainerName, new ContainerStopParameters
            {
                WaitBeforeKillSeconds = 10
            }, ct);
        }
        catch (DockerContainerNotFoundException)
        {
            return;
        }

        for (var i = 0; i < 5; i++)
        {
            try
            {
                var inspect = await _docker.Containers.InspectContainerAsync(ContainerName, ct);
                if (inspect.State.Status is "exited" or "dead" or "created")
                {
                    return;
                }
            }
            catch (DockerContainerNotFoundException)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }

        _logger.LogWarning("Network container '{Container}' did not stop gracefully — killing", ContainerName);

        try
        {
            await _docker.Containers.KillContainerAsync(ContainerName, new ContainerKillParameters(), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to kill network container '{Container}'", ContainerName);
        }
    }

    private async Task<(string? Json, string? Error)> ExecStatusAsync(CancellationToken ct)
    {
        try
        {
            var exec = await _docker.Exec.ExecCreateContainerAsync(ContainerName, new ContainerExecCreateParameters
            {
                Cmd = ["enclave", "status", "--json"],
                AttachStdout = true,
                AttachStderr = true
            }, ct);

            using var stream = await _docker.Exec.StartAndAttachContainerExecAsync(exec.ID, false, ct);
            var (stdout, stderr) = await stream.ReadOutputToEndAsync(ct);

            var inspect = await _docker.Exec.InspectContainerExecAsync(exec.ID, ct);
            if (inspect.ExitCode != 0)
            {
                var combined = $"{stderr} {stdout}";

                // WORKAROUND — remove once the Enclave heartbeat margin is fixed.
                //
                // The Enclave CLI determines whether a profile is "running" by checking a PID
                // file whose heartbeat timestamp must be within a 20-second staleness window
                // (PidFile.PermittedDrift). The daemon refreshes this heartbeat every 15 seconds
                // (PidFile.WriteInterval), leaving only a 5-second margin. Inside a Docker
                // container, the heartbeat can occasionally fire late — CPU contention, thread
                // pool scheduling delays, or the chmod fork that runs on every heartbeat write
                // (PidFileExtensions.Save calls Exec.TouchAndSetUnixFilePermissions before each
                // File.WriteAllBytes) — causing the PID file to cross the staleness threshold
                // even though the daemon process is alive and functioning normally.
                //
                // When this happens, `enclave status` returns exit code 1 with "There are no
                // Enclave networks running", which would otherwise be treated as a fatal poll
                // error that immediately aborts the monitoring loop and fires a critical
                // infrastructure alert. That's a false alarm — the daemon hasn't crashed, its
                // heartbeat file just went momentarily stale.
                //
                // By returning (null, null) here, we treat this as an empty poll (same as a null
                // status response) so the monitoring loop keeps polling. If the daemon genuinely
                // stopped, every subsequent poll will also fail, and the monitoring window will
                // expire naturally with "Network container did not return status within the
                // monitoring window" — which is the correct diagnosis for an actual failure.
                if (combined.Contains("no Enclave networks running", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation(
                        "enclave status reports no networks running — likely a transient PID file heartbeat " +
                        "staleness issue (5-second margin between 15-second write interval and 20-second drift " +
                        "window), will keep polling");

                    return (null, null);
                }

                var detail = !string.IsNullOrWhiteSpace(stderr) ? stderr
                    : !string.IsNullOrWhiteSpace(stdout) ? stdout
                    : "(no output)";

                _logger.LogWarning("enclave status exited with code {ExitCode}, stderr: {Stderr}, stdout: {Stdout}",
                    inspect.ExitCode, stderr, stdout);

                return (null, $"enclave status exited with code {inspect.ExitCode}: {detail}");
            }

            return (stdout, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, ExtractDockerMessage(ex.Message));
        }
    }

    private static string ExtractDockerMessage(string raw)
    {
        var idx = raw.IndexOf("response=", StringComparison.Ordinal);
        if (idx >= 0)
        {
            var jsonPart = raw[(idx + "response=".Length)..];
            try
            {
                using var doc = JsonDocument.Parse(jsonPart);
                if (doc.RootElement.TryGetProperty("message", out var msg))
                {
                    return msg.GetString() ?? raw;
                }
            }
            catch (JsonException) { }
        }

        return raw;
    }

    private static (EnclaveStatus? Status, string? Error) DeserializeStatus(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, "input was null or empty");
        }

        try
        {
            return (JsonSerializer.Deserialize<EnclaveStatus>(json, JsonOpts), null);
        }
        catch (JsonException ex)
        {
            return (null, ex.Message);
        }
    }
}
