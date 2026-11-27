using System;
using System.Text.Json.Serialization;

namespace RbSquadLauncher.Models;

/// <summary>
/// RB's current server info as returned by the bridge's <c>/server</c> endpoint
/// and nested under <c>server</c> in <c>/join?format=json</c>.
/// </summary>
public sealed class ServerInfo
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
    [JsonPropertyName("players")] public int Players { get; set; }
    [JsonPropertyName("maxPlayers")] public int MaxPlayers { get; set; }
    [JsonPropertyName("map")] public string? Map { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("sessionId")] public string? SessionId { get; set; }
    [JsonPropertyName("updatedAt")] public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>True when the current map name looks like a seeding layer (e.g. Logar_Seed_v1).</summary>
    [JsonIgnore]
    public bool IsSeedingMap =>
        !string.IsNullOrEmpty(Map) && Map.Contains("seed", StringComparison.OrdinalIgnoreCase);
}
