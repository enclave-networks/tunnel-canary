using System.Text.Json.Serialization;

namespace TunnelCanary.Models
{
    [JsonConverter(typeof(JsonStringEnumConverter<TunnelType>))]
    public enum TunnelType
    {
        Direct = 0,
        Relayed = 1
    }
    // Mirrors the JSON structure returned by `enclave status --json` inside the network container.
    // Many of these types aren't referenced directly in C# but are required for deserialization
    // to map the full response. See docs/fabric-cli.md for the status schema reference.
    public record EnclaveStatus(
        [property: JsonPropertyName("productVersion")] string? ProductVersion,
        [property: JsonPropertyName("profile")] StatusProfile? Profile,
        [property: JsonPropertyName("policy")] StatusPolicy? Policy,
        [property: JsonPropertyName("peers")] StatusPeer[]? Peers
    );

    public record StatusProfile(
        [property: JsonPropertyName("desiredState")] string? DesiredState,
        [property: JsonPropertyName("profileName")] string? ProfileName,
        [property: JsonPropertyName("guid")] Guid? Guid,
        [property: JsonPropertyName("virtualAddress")] string? VirtualAddress,
        [property: JsonPropertyName("virtualSubnetMask")] string? VirtualSubnetMask,
        [property: JsonPropertyName("virtualNetwork")] string? VirtualNetwork,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("hostnames")] string[]? Hostnames,
        [property: JsonPropertyName("certificate")] Certificate? Certificate
    );

    public record StatusPolicy(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("isCentrallyManaged")] bool IsCentrallyManaged,
        [property: JsonPropertyName("trustRequirements")] StatusTrustRequirement[]? TrustRequirements,
        [property: JsonPropertyName("tags")] StatusTag[]? Tags,
        [property: JsonPropertyName("policies")] StatusPolicyEntry[]? Policies
    );

    public record StatusPolicyEntry(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("applyAs")] string? ApplyAs,
        [property: JsonPropertyName("trustRequirements")] string[]? TrustRequirements,
        [property: JsonPropertyName("allRequirementsMet")] bool AllRequirementsMet,
        [property: JsonPropertyName("isGateway")] bool IsGateway,
        [property: JsonPropertyName("withinActiveHours")] bool WithinActiveHours
    );

    public record StatusTrustRequirement(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("isMet")] bool IsMet,
        [property: JsonPropertyName("description")] string? Description
    );

    public record StatusTag(
        [property: JsonPropertyName("tag")] string? Tag,
        [property: JsonPropertyName("isMet")] bool IsMet
    );

    public record StatusPeer(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("guid")] Guid Guid,
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("subscriptionState")] string? SubscriptionState,
        [property: JsonPropertyName("isAdministrativelyDown")] bool IsAdministrativelyDown,
        [property: JsonPropertyName("tunnel")] StatusPeerTunnel? Tunnel,
        [property: JsonPropertyName("candidates")] StatusPeerCandidate[]? Candidates,
        [property: JsonPropertyName("virtualAddress")] string? VirtualAddress,
        [property: JsonPropertyName("virtualSubnetMask")] string? VirtualSubnetMask,
        [property: JsonPropertyName("virtualNetwork")] string? VirtualNetwork,
        [property: JsonPropertyName("roundTripTime")] double RoundTripTime,
        [property: JsonPropertyName("distanceKm")] double? DistanceKm,
        [property: JsonPropertyName("millisecondsSinceLastActivity")] long MillisecondsSinceLastActivity,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("hostnames")] string[]? Hostnames,
        [property: JsonPropertyName("gatewayFor")] string[]? GatewayFor,
        [property: JsonPropertyName("backupGatewayFor")] string[]? BackupGatewayFor,
        [property: JsonPropertyName("policies")] StatusPolicyReference[]? Policies,
        [property: JsonPropertyName("certificate")] Certificate? Certificate
    )
    {
        public string Label => string.IsNullOrWhiteSpace(Description) ? Name : $"{Description} ({Name})";
    }

    public record StatusPeerTunnel(
        [property: JsonPropertyName("type")] TunnelType? Type,
        [property: JsonPropertyName("protocolType")] string? ProtocolType,
        [property: JsonPropertyName("protocolEndPoint")] string? ProtocolEndPoint,
        [property: JsonPropertyName("localEndPoint")] string? LocalEndPoint,
        [property: JsonPropertyName("created")] DateTime Created,
        [property: JsonPropertyName("age")] double Age,
        [property: JsonPropertyName("totalBytesIn")] long TotalBytesIn,
        [property: JsonPropertyName("totalBytesOut")] long TotalBytesOut,
        [property: JsonPropertyName("totalFramesIn")] long TotalFramesIn,
        [property: JsonPropertyName("totalFramesOut")] long TotalFramesOut
    );

    public record StatusPeerCandidate(
        [property: JsonPropertyName("endPoint")] string? EndPoint,
        [property: JsonPropertyName("type")] string? Type
    );

    public record StatusPolicyReference(
        [property: JsonPropertyName("policyId")] string? PolicyId,
        [property: JsonPropertyName("allPeerRequirementsMet")] bool AllPeerRequirementsMet
    );

    public record Certificate(
        [property: JsonPropertyName("subjectDistinguishedName")] string? SubjectDistinguishedName,
        [property: JsonPropertyName("notAfter")] long? NotAfter,
        [property: JsonPropertyName("notBefore")] long? NotBefore
    );
}
