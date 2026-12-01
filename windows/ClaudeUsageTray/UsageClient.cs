using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ClaudeUsageTray;

internal sealed record UsageWindow(double Percent, DateTimeOffset? ResetsAt);

internal sealed record Usage(UsageWindow? Session, UsageWindow? Week, UsageWindow? WeekOpus, DateTimeOffset FetchedAt);

internal sealed class AuthException(string msg) : Exception(msg);

/// <summary>
/// Reads the usage limits that claude.ai shows under Settings › Usage (and Claude Code under /usage).
///  - sk-ant-oat… (Claude Code OAuth token): api.anthropic.com/api/oauth/usage
///  - anything else is treated as the claude.ai "sessionKey" cookie: claude.ai/api/organizations/{org}/usage
/// These endpoints are not part of the documented public API and may change.
/// </summary>
internal sealed class UsageClient
{
    private const string BrowserUa =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

    private static readonly HttpClient Http = new(new HttpClientHandler { UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    private static readonly string CredentialsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");

    private readonly Config _config;

    public UsageClient(Config config) => _config = config;

    /// <summary>Returns a short description of where the key comes from (for the menu).</summary>
    public string TokenSource =>
        !string.IsNullOrWhiteSpace(_config.Token)
            ? (_config.Token.StartsWith("sk-ant-oat") ? "eigener OAuth-Token" : "claude.ai-sessionKey")
            : "Claude Code (.credentials.json)";

    public async Task<Usage> FetchAsync(CancellationToken ct = default)
    {
        string token = _config.Token.Trim();
        if (token.Length == 0) token = ReadClaudeCodeToken();

        using var doc = token.StartsWith("sk-ant-oat")
            ? await FetchOAuthAsync(token, ct)
            : await FetchWebAsync(token, ct);
        return Parse(doc.RootElement);
    }

    /// <summary>Claude Code keeps its OAuth token in ~/.claude/.credentials.json and refreshes it
    /// itself, so the file is read again on every poll.</summary>
    private static string ReadClaudeCodeToken()
    {
        if (!File.Exists(CredentialsPath))
            throw new AuthException("Kein Schlüssel: Claude Code nicht gefunden – bitte sessionKey eintragen");

        using var doc = JsonDocument.Parse(File.ReadAllText(CredentialsPath));
        if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var o) ||
            !o.TryGetProperty("accessToken", out var at) || at.GetString() is not { Length: > 0 } token)
            throw new AuthException("Kein accessToken in .credentials.json");

        if (o.TryGetProperty("expiresAt", out var exp) && exp.TryGetInt64(out long ms) &&
            DateTimeOffset.FromUnixTimeMilliseconds(ms) < DateTimeOffset.UtcNow)
            throw new AuthException("Claude-Code-Token abgelaufen – Claude Code kurz starten oder sessionKey eintragen");

        return token;
    }

    private static Task<JsonDocument> FetchOAuthAsync(string token, CancellationToken ct) =>
        GetJsonAsync("https://api.anthropic.com/api/oauth/usage", req =>
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            req.Headers.UserAgent.ParseAdd("ClaudeUsageTray/1.0");
        }, ct);

    private async Task<JsonDocument> FetchWebAsync(string sessionKey, CancellationToken ct)
    {
        void Headers(HttpRequestMessage req)
        {
            req.Headers.Add("Cookie", $"sessionKey={sessionKey}");
            req.Headers.UserAgent.ParseAdd(BrowserUa);
            req.Headers.Referrer = new Uri("https://claude.ai/settings/usage");
        }

        if (string.IsNullOrEmpty(_config.OrgId))
        {
            _config.OrgId = await FindOrgAsync(Headers, ct);
            _config.Save();
        }

        try
        {
            return await GetJsonAsync($"https://claude.ai/api/organizations/{_config.OrgId}/usage", Headers, ct);
        }
        catch
        {
            _config.OrgId = null; // look it up again next time
            _config.Save();
            throw;
        }
    }

    private static async Task<string> FindOrgAsync(Action<HttpRequestMessage> headers, CancellationToken ct)
    {
        using var doc = await GetJsonAsync("https://claude.ai/api/organizations", headers, ct);
        string? fallback = null;
        foreach (var org in doc.RootElement.EnumerateArray())
        {
            if (!org.TryGetProperty("uuid", out var u) || u.GetString() is not { Length: > 0 } uuid) continue;
            fallback ??= uuid;
            if (org.TryGetProperty("capabilities", out var caps) && caps.ValueKind == JsonValueKind.Array &&
                caps.EnumerateArray().Any(c => c.GetString() == "chat"))
                return uuid;
        }
        return fallback ?? throw new Exception("Keine Organisation im claude.ai-Konto gefunden");
    }

    private static async Task<JsonDocument> GetJsonAsync(string url, Action<HttpRequestMessage> headers, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        headers(req);

        using var resp = await Http.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);
        if (resp.IsSuccessStatusCode) return JsonDocument.Parse(body);

        throw resp.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new AuthException("Schlüssel ungültig oder abgelaufen (HTTP 401)"),
            HttpStatusCode.Forbidden => new AuthException(
                body.Contains("cloudflare", StringComparison.OrdinalIgnoreCase) || body.Contains("<html", StringComparison.OrdinalIgnoreCase)
                    ? "claude.ai blockiert die Anfrage (HTTP 403, Cloudflare)"
                    : "Zugriff verweigert (HTTP 403)"),
            _ => new Exception($"HTTP {(int)resp.StatusCode}: {body[..Math.Min(body.Length, 200)]}"),
        };
    }

    internal static Usage Parse(JsonElement o) => new(
        Window(o, "five_hour"),
        Window(o, "seven_day"),
        Window(o, "seven_day_opus"),
        DateTimeOffset.Now);

    private static UsageWindow? Window(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) return null;
        if (!w.TryGetProperty("utilization", out var u) || u.ValueKind != JsonValueKind.Number) return null;

        DateTimeOffset? reset = null;
        if (w.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(r.GetString(), out var parsed))
            reset = parsed;
        return new UsageWindow(u.GetDouble(), reset);
    }
}
