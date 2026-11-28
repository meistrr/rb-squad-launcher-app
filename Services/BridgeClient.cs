using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RbSquadLauncher.Models;

namespace RbSquadLauncher.Services;

/// <summary>Talks to the RB Squad launcher bridge over HTTP.</summary>
public sealed class BridgeClient
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public string BaseUrl { get; set; } = "http://127.0.0.1:3000";
    public string ApiKey { get; set; } = "";

    private Uri BuildUri(string path)
    {
        var baseUri = new Uri(BaseUrl.TrimEnd('/') + "/");
        return new Uri(baseUri, path.TrimStart('/'));
    }

    private HttpRequestMessage NewRequest(string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, BuildUri(path));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        return req;
    }

    private async Task<T> GetJsonAsync<T>(string path, CancellationToken ct)
    {
        using var req = NewRequest(path);
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!res.IsSuccessStatusCode)
        {
            string? message = null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out var err))
                    message = err.GetString();
            }
            catch { /* non-JSON error body */ }

            throw new BridgeException(
                message ?? $"Bridge returned HTTP {(int)res.StatusCode} {res.ReasonPhrase}",
                (int)res.StatusCode);
        }

        var value = JsonSerializer.Deserialize<T>(body, Json);
        if (value is null)
            throw new BridgeException("Bridge returned an empty response.", (int)res.StatusCode);
        return value;
    }

    // The app launches the returned link with the OS shell, so a hijacked or spoofed bridge
    // must not be able to hand us anything but a Squad joinlobby link — otherwise it could
    // make us open an arbitrary protocol handler or executable. Allowlist the exact shape:
    // steam://joinlobby/<Squad appid>/<lobbyId>[/<ownerSteamId>], digits only.
    private static readonly Regex JoinLinkPattern = new(
        @"^steam://joinlobby/393380/[0-9]+(/[0-9]+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True only for a well-formed Squad joinlobby link that is safe to open.</summary>
    public static bool IsTrustedJoinLink(string? url) =>
        !string.IsNullOrEmpty(url) && JoinLinkPattern.IsMatch(url);

    /// <summary>Resolve RB's session, ensure the party, and return the join link + server info.</summary>
    /// <param name="fresh">Skip the bridge's lookup cache so a restarted server session is picked up.</param>
    public async Task<JoinResult> JoinAsync(bool fresh = false, CancellationToken ct = default)
    {
        var result = await GetJsonAsync<JoinResult>(
            fresh ? "/join?format=json&fresh" : "/join?format=json", ct).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(result.Url) && !IsTrustedJoinLink(result.Url))
            throw new BridgeException("The bridge returned a link that is not a Squad join link; refusing to open it.");

        return result;
    }

    /// <summary>Current RB server info and EOS session id.</summary>
    public Task<ServerInfo> GetServerAsync(CancellationToken ct = default) =>
        GetJsonAsync<ServerInfo>("/server", ct);
}

/// <summary>An error returned by, or reaching, the bridge.</summary>
public sealed class BridgeException : Exception
{
    public int StatusCode { get; }

    public BridgeException(string message, int statusCode = 0) : base(message)
    {
        StatusCode = statusCode;
    }
}
