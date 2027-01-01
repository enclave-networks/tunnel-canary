# Design Decisions

This document records intentional design choices and trade-offs for Tunnel Canary.

## No authentication

The API has no built-in authentication. It is expected to be deployed behind a reverse proxy or firewall that controls access. If exposing to untrusted networks, add authentication at the proxy layer.

## Secrets stored in plain text

Notification channel secrets (Slack webhook URLs, Pushover API tokens) are stored in plain text in `data/state.json`. This is a deliberate simplicity trade-off for a single-purpose appliance. Protect the data volume accordingly.

## Two Enclave containers

The stack runs two separate Enclave containers with distinct roles:

- **enclave-access** shares the tunnel-canary container's network namespace (`network_mode: service:tunnel-canary`), providing persistent access to the dashboard via Enclave on port 80. No ports are exposed to the host.
- **enclave-probe** runs on the host network (`network_mode: host`) and is cycled by tunnel-canary during each health check. The peers in its policy determine which connections are monitored.

Each container has its own enrolment key, config volume, and identity.

Sharing a network namespace has a catch: if tunnel-canary restarts after enclave-access, Docker leaves enclave-access on the old network, without `eth0`. The health check on enclave-access looks for `eth0` and restarts the container when it is missing, so the order the two containers restart in doesn't matter.

## Enclave config volumes

Each Enclave container persists its identity in a separate Docker volume (`tunnel-canary-enclave-access` and `tunnel-canary-enclave-probe`) at `/etc/enclave`. Once enrolled, the agent is bound to that identity. If you change an enrolment key, the corresponding volume must be removed to force re-enrolment:

```bash
docker compose down
docker volume rm tunnel-canary_tunnel-canary-enclave-access
docker volume rm tunnel-canary_tunnel-canary-enclave-probe
docker compose up -d
```

## CalVer versioning

Releases use calendar versioning: `YYYY.M.D.<build>` (e.g. `2026.5.5.12`). The version is set at Docker build time via the `VERSION` build arg, baked into the assembly as `InformationalVersion`, and displayed in the dashboard header. Local builds default to `0.0.0-dev`.

## Single last result (no history)

`AppState.LastResult` only stores the most recent check result. This is intentional — the service is a real-time health signal, not a time-series store. If historical analysis is needed, consume the notification outputs (Slack/Pushover) or add an external log drain.

## Activity log kept for 24 hours, bounded by age only

The dashboard activity log is held in memory on the server and pruned by age, not by entry count. `Status.LogRetention` (24 hours) is the single value that decides how far back the log reaches: the server keeps every entry younger than that, and the browser mirrors the server's list without a limit of its own, dropping entries as the server ages them out. There is deliberately no second cap, because two limits would make it unclear which one was in effect.

The trade-off is that the log has no upper bound on entry count. Every status push over Server-Sent Events carries the whole log, so a failure that logs every second for hours (for example a status poll that keeps failing) makes each push proportionally larger. That is accepted for a single-operator dashboard; if it becomes a problem, the fix is to send log deltas rather than to add a count cap.

## Server-Sent Events for dashboard updates

The dashboard receives real-time updates via a Server-Sent Events stream (`GET /api/status/stream`) rather than polling. The `Status` singleton notifies a `StatusBroadcast` service on every state change, which signals per-consumer `Channel<byte>` instances. Each SSE connection reads from its own channel and pushes the full status snapshot to the browser. The browser's built-in `EventSource` API handles reconnection automatically.

## Tailwind CLI downloaded as `latest`

The Dockerfile fetches the latest Tailwind standalone CLI rather than pinning a version. Tailwind v4 has a stable output for the utility classes we use. If a breaking change lands, pin the version at that point.

## .NET 10 (preview)

The project targets `net10.0` which is currently in preview. This is intentional — the service is internal tooling and the preview SDK is stable enough for this use case.

## Explicit Program class (no top-level statements)

`Program.cs` uses a traditional `class Program` / `Main` entry point rather than C# top-level statements. This is a readability preference — the class boundary makes the entry point explicit.

## `fabric-cli.md` lives in `/docs`

The Enclave CLI reference is development documentation, not user-facing. It lives in `docs/` rather than the repo root.
