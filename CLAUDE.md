# Tunnel Canary

.NET 10 minimal API service that monitors Enclave tunnel connectivity by cycling a Docker container through start/evaluate/stop.

## Build & Run

```bash
dotnet build --warnaserror        # build
dotnet test                       # test (no test project yet)
docker build -t ghcr.io/enclave-networks/tunnel-canary/tunnel-canary .  # build docker image locally
docker compose up -d              # run the stack
```

## Project Layout

- `src/` — application source (single project, `tunnel-canary.csproj`)
- `docs/` — design and reference documentation

## Working Style

- **Clarity over brevity in all human-readable text.** Every piece of text a human reads — UI labels, error messages, code comments, log output — must give the reader enough context to understand without digging. Say what failed, what it was trying to do, and why. Don't use symbols or placeholders when words would be clearer. Be generous to the reader in comments — explain the why, the context, the gotchas. Don't write a one-liner when a paragraph would actually help someone.
- **No redundancy.** Every UI element should carry distinct information. If two things say the same thing, one shouldn't exist.

## Key Documentation

**Read these before doing any work.** They contain design decisions, coding conventions, and reference material that directly affect how code should be written.

- **[docs/design.md](docs/design.md)** — intentional design decisions and trade-offs (auth, secrets, persistence, polling, versioning)
- **[docs/style.md](docs/style.md)** — C# coding conventions (line separation, braces, logging, configuration)
- **[docs/fabric-cli.md](docs/fabric-cli.md)** — Enclave CLI commands and JSON status structure reference
