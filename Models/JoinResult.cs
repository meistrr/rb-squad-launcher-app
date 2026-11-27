using System;
using System.Text.Json.Serialization;

namespace RbSquadLauncher.Models;

/// <summary>
/// The payload from the bridge's <c>/join?format=json</c>: the hosted party plus
/// the resolved <see cref="ServerInfo"/>. The <see cref="Url"/> is the
/// steam://joinlobby link to open locally.
/// </summary>
public sealed class JoinResult
{
    [JsonPropertyName("session")] public string? Session { get; set; }
    [JsonPropertyName("partyId")] public string? PartyId { get; set; }
    [JsonPropertyName("steamLobbyId")] public string? SteamLobbyId { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("createdAt")] public DateTimeOffset? CreatedAt { get; set; }
    [JsonPropertyName("server")] public ServerInfo? Server { get; set; }
}
