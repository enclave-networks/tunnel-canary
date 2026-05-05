# Tunnel Canary

Periodic health checker for [Enclave](https://enclave.io) tunnel connectivity. Starts an Enclave container, monitors peer connections and tunnel stability, then evaluates the result and sends alerts when problems are detected reaching either the Discovery Service, or other systems defined in the Enclave policy.

## Deployment

```bash
cp .env.example .env    # copy and edit with your values
docker compose up -d
```

The stack runs two Enclave containers:

- **enclave-access** — provides persistent access to the dashboard via Enclave. Shares the tunnel-canary container's network namespace using `network_mode: service:tunnel-canary`, so no ports are exposed to the host.
- **enclave-probe** — cycled by tunnel-canary during each health check (start, monitor, stop). Runs on the host network.

The dashboard is accessible via the enclave-access container at `http://<enclave-access-ip>`.

## Configuration

All configuration is via environment variables in `.env`. The dashboard also provides a UI for exclusions and notification channels.

### Required

| Variable | Description |
|----------|-------------|
| `ENCLAVE_ACCESS_ENROLMENT_KEY` | Enrolment key for the access container. This identity provides persistent Enclave access to the dashboard. |
| `ENCLAVE_PROBE_ENROLMENT_KEY` | Enrolment key for the probe container. This identity is cycled during each health check, and the peers in its policy determine which connections are monitored. |

### Optional

| Variable | Example | Description |
|----------|---------|-------------|
| `DOCKER_GID` | `999` | GID of the group that owns `/var/run/docker.sock`. Defaults to `0` (Docker Desktop). On Linux, find it with `stat -c '%g' /var/run/docker.sock`. If wrong, checks will fail with "Docker daemon access denied". |
| `EXCLUDED_SYSTEM_IDS` | `V8DKY,ABC123` | Comma-separated system IDs to exclude from monitoring. Excluded peers still appear in the dashboard but don't affect check results. |

### Notification channels

Set the relevant environment variables to create notification channels on startup. Channels can also be managed via the dashboard Notifications tab.

| Variable | Example | Description |
|----------|---------|-------------|
| `SLACK_WEBHOOK_URL` | `https://hooks.slack.com/services/...` | Slack incoming webhook URL |
| `PUSHOVER_API_TOKEN` | `axxxxx` | Pushover API token (requires `PUSHOVER_USER_KEY` too) |
| `PUSHOVER_USER_KEY` | `uxxxxx` | Pushover user key |
| `NTFY_TOPIC` | `tunnel-canary` | Ntfy topic name |

Alerts are suppressed after the first notification until the issue recovers, at which point a recovery notification is sent.
