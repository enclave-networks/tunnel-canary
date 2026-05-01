# Design Decisions

This document records intentional design choices and trade-offs for Tunnel Canary.

## No authentication

The API has no built-in authentication. It is expected to be deployed behind a reverse proxy or firewall that controls access. If exposing to untrusted networks, add authentication at the proxy layer.

## Secrets stored in plain text

Notification channel secrets (Slack webhook URLs, Pushover API tokens) are stored in plain text in `data/state.json`. This is a deliberate simplicity trade-off for a single-purpose appliance. Protect the data volume accordingly.

## Enclave config volume

The `enclave-config` Docker volume persists the Enclave agent identity at `/etc/enclave`. Once enrolled, the agent is bound to that identity. If you change `ENCLAVE_ENROLMENT_KEY`, the existing volume must be removed to force re-enrolment:

```bash
docker compose down
docker volume rm tunnel-canary_enclave-config
docker compose up -d
```

## Single last result (no history)

`AppState.LastResult` only stores the most recent check result. This is intentional — the service is a real-time health signal, not a time-series store. If historical analysis is needed, consume the notification outputs (Slack/Pushover) or add an external log drain.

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
