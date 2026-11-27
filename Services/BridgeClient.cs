using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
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

    /// <summary>Resolve RB's session, ensure the party, and return the join link + server info.</summary>
    /// <param name="fresh">Skip the bridge's lookup cache so a restarted server session is picked up.</param>
    public Task<JoinResult> JoinAsync(bool fresh = false, CancellationToken ct = default) =>
        GetJsonAsync<JoinResult>(fresh ? "/join?format=json&fresh" : "/join?format=json", ct);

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
