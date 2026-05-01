# C# Style Guide

Conventions for this codebase. Follow these when writing or modifying code.

## Line separation

Separate logical steps within a method with blank lines. A "step" is a distinct action: setting up state, calling an external service, handling an error path, persisting data.

```csharp
// Good — each step breathes
result.NotificationSent = true;

try
{
    await _notifier.NotifyAsync(result, ct);
}
catch (Exception ex)
{
    _logger.LogError(ex, "Failed to send notifications");
}

await _store.MutateAsync(s => s.LastResult = result);
```

```csharp
// Bad — wall of code, hard to scan
result.NotificationSent = true;
try
{
    await _notifier.NotifyAsync(result, ct);
}
catch (Exception ex)
{
    _logger.LogError(ex, "Failed to send notifications");
}
await _store.MutateAsync(s => s.LastResult = result);
```

## Braces

Always use braces on their own line for `try`, `catch`, `if`, `else`, `for`, `foreach`, `while`. No single-line `try { ... } catch { ... }` blocks.

```csharp
// Good
try
{
    await StopContainerAsync(ct);
}
catch (Exception ex)
{
    _logger.LogWarning(ex, "Failed to stop container");
}

// Bad
try { await StopContainerAsync(ct); }
catch (Exception ex) { _logger.LogWarning(ex, "Failed to stop container"); }
```

No exceptions for single-statement bodies — always use braces.

## Logging

Use `ILogger` exclusively. Do not write to secondary log sinks directly — the `DashboardLoggerProvider` captures recent entries for the UI automatically.

Use structured log templates with named placeholders, not string interpolation:

```csharp
// Good
_logger.LogInformation("All {Count} monitored peers connected", connected);

// Bad
_logger.LogInformation($"All {connected} monitored peers connected");
```

## Comments

Default to no comments. Add one only when the *why* is non-obvious: a workaround, a hidden constraint, a value that looks wrong but is intentional. Don't explain what the code does.

```csharp
// Good — explains why something unexpected is happening
// aspnet:10.0 ships 'ubuntu' at UID/GID 1000
USER ubuntu

// Bad — restates the code
// Stop the container
await StopContainerAsync(ct);
```

## Configuration

Don't make things configurable that are fixed by the project's own infrastructure. The Docker container name and state file path are defined by this project's `docker-compose.yml` — they are constants, not settings.

Runtime-detectable values (like the Docker socket path varying by OS) belong in code, not config files.
