# Enclave Fabric CLI Reference

Reference for the Enclave CLI commands and data structures used by Tunnel Canary.

## Key Commands

### `enclave start`

Start the Enclave fabric in the background.

```
enclave start [--profile <name>]
```

### `enclave stop`

Stop a running instance of Enclave.

```
enclave stop [--profile <name>] [--all]
```

### `enclave status --json`

Display machine-readable status of the running Enclave fabric.

```
enclave status --json [--profile <name>]
```

## JSON Status Structure

All property names are camelCase. Enums are serialised as strings.

### Root Object

| Field | Type | Description |
|-------|------|-------------|
| `productVersion` | string? | Enclave version |
| `profile` | StatusProfile | Local system profile |
| `policy` | StatusPolicy? | Policy configuration from the platform |
| `peers` | StatusPeer[] | All peer connections |
| `capabilities` | StatusMiddleware[] | Middleware/capability status |
| `userAuthentication` | StatusUserAuthentication? | User auth state |
| `tapInterfaceName` | string? | Virtual adapter name |
| `tapInterfacePhysicalAddress` | string? | Virtual adapter MAC |
| `logFileName` | string | Path to log file |

### StatusProfile

| Field | Type | Description |
|-------|------|-------------|
| `desiredState` | enum | `Stopped` or `Running` |
| `profileName` | string | Profile identifier |
| `guid` | guid | System identity |
| `virtualAddress` | string? | Assigned virtual IP |
| `virtualSubnetMask` | string? | Virtual subnet mask |
| `virtualNetwork` | string? | Virtual network CIDR |
| `localPort` | long | Local listening port |
| `connectTimeout` | long | Connection timeout |
| `persistentKeepaliveInterval` | int | Keepalive interval |
| `description` | string? | System description |
| `hostnames` | string[]? | Assigned hostnames |
| `gatewayFor` | string[] | Subnets this system gateways |
| `certificate` | Certificate | Identity certificate |

### StatusPeer (the core of what we monitor)

| Field | Type | Description |
|-------|------|-------------|
| `name` | string | Peer identity (certificate CN) |
| `guid` | guid | Peer system identity |
| `type` | enum | `Regular` or `DiscoveryService` |
| `subscriptionState` | enum | `Pending`, `Subscribing`, `Subscribed`, `Unsubscribed` |
| `isAdministrativelyDown` | bool | Manually disabled |
| `tunnel` | StatusPeerTunnel? | **Non-null when connected, null when down** |
| `candidates` | StatusPeerCandidate[]? | Endpoints being tried (when tunnel is null) |
| `virtualAddress` | string? | Peer's virtual IP |
| `virtualSubnetMask` | string? | Peer's subnet mask |
| `virtualNetwork` | string? | Peer's virtual network CIDR |
| `roundTripTime` | double | RTT in milliseconds (-1 = error) |
| `distanceKm` | double? | Geographic distance |
| `millisecondsSinceLastActivity` | long | Time since last packet |
| `description` | string? | Peer description |
| `hostnames` | string[] | Peer hostnames |
| `gatewayFor` | string[] | Subnets this peer gateways |
| `backupGatewayFor` | string[] | Backup gateway subnets |
| `policies` | StatusPolicyReference[] | Policies linking to this peer |
| `certificate` | Certificate? | Peer certificate |

### StatusPeerTunnel

Present when a tunnel is established; null when the peer is disconnected.

| Field | Type | Description |
|-------|------|-------------|
| `type` | enum | `Direct` or `Relayed` |
| `protocolType` | string | Protocol (e.g. `Udp`) |
| `protocolEndPoint` | string? | Remote endpoint address:port |
| `localEndPoint` | string? | Local endpoint address:port |
| `created` | datetime | When the tunnel was established |
| `age` | double | Tunnel age in seconds |
| `totalBytesIn` | long | Lifetime bytes received |
| `totalBytesOut` | long | Lifetime bytes sent |
| `totalFramesIn` | long | Lifetime frames received |
| `totalFramesOut` | long | Lifetime frames sent |
| `bytesInDelta` | long | Bytes received since last poll |
| `bytesOutDelta` | long | Bytes sent since last poll |
| `framesInDelta` | long | Frames received since last poll |
| `framesOutDelta` | long | Frames sent since last poll |
| `maximumSendRate` | double | Max send rate |
| `maximumReceiveRate` | double | Max receive rate |
| `pendingPackets` | long? | Packets awaiting send |

### StatusPeerCandidate

| Field | Type | Description |
|-------|------|-------------|
| `endPoint` | string | Candidate endpoint address:port |
| `type` | enum | `Direct` or `Relayed` |

### StatusPolicy

| Field | Type | Description |
|-------|------|-------------|
| `status` | enum | `Unapproved`, `Revoked`, `Enabled`, `Disabled` |
| `isCentrallyManaged` | bool | Whether policy is managed by the platform |
| `configuration` | dict | Key-value config pairs |
| `trustRequirements` | StatusTrustRequirement[] | Trust requirements |
| `tags` | StatusTag[] | Tags assigned to this system |
| `policies` | StatusPolicyEntry[] | Individual policy entries |

### StatusPolicyEntry

| Field | Type | Description |
|-------|------|-------------|
| `id` | string? | Policy ID |
| `name` | string? | Policy name |
| `applyAs` | enum | `None`, `Sender`, `Receiver` |
| `trustRequirements` | string[] | Required trust requirement IDs |
| `allRequirementsMet` | bool | Whether all trust requirements are satisfied |
| `isGateway` | bool | Whether this is a gateway policy |
| `gatewayPriority` | enum | `Balanced`, `Ordered`, `Geographic` |
| `withinActiveHours` | bool | Whether currently within active hours |
| `acls` | StatusAclPolicy[] | Access control rules |
| `gateways` | StatusGatewayPolicy[] | Gateway routes |
| `activeHours` | StatusActiveHoursPolicy? | Time-based access window |

### StatusTrustRequirement

| Field | Type | Description |
|-------|------|-------------|
| `id` | string? | Requirement ID |
| `type` | enum | `UserAuthentication` or `PublicIp` |
| `parameters` | dict? | Requirement parameters |
| `isMet` | bool | Whether the requirement is currently satisfied |
| `description` | string? | Human-readable description |

### StatusTag

| Field | Type | Description |
|-------|------|-------------|
| `tag` | string? | Tag name |
| `isMet` | bool | Whether the tag condition is met |

### Certificate

| Field | Type | Description |
|-------|------|-------------|
| `subjectDistinguishedName` | string | Certificate subject |
| `notAfter` | datetime | Certificate expiry |

## Monitoring Logic

### Discovery Service Reachability

Find the peer where `type == "DiscoveryService"`. If `tunnel` is non-null, the Discovery Service is reachable.

### Connection Health

For each peer where `type == "Regular"`:
- **Connected**: `tunnel` is non-null
- **Disconnected**: `tunnel` is null and `isAdministrativelyDown` is false
- **Disabled**: `isAdministrativelyDown` is true (expected, not an alert)
- **Connecting**: `tunnel` is null but `candidates` is non-empty

### Connection Drop Detection

Compare successive polls. A peer that had a non-null `tunnel` in the previous poll but null in the current poll has dropped.

### Subscription Lifecycle

Normal flow: `Pending` → `Subscribing` → `Subscribed`. A peer stuck in `Pending` or `Subscribing` for an extended period may indicate a problem. `Unsubscribed` means the peer has been removed from the subscription.
