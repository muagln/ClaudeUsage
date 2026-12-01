using System.Text.Json;

namespace ClaudeUsageTray;

/// <summary>Settings stored in %APPDATA%\ClaudeUsageTray\config.json.</summary>
internal sealed class Config
{
    /// <summary>Optional claude.ai "sessionKey" cookie (sk-ant-sid…) or OAuth token (sk-ant-oat…).
    /// Empty = use the Claude Code token from %USERPROFILE%\.claude\.credentials.json.</summary>
    public string Token { get; set; } = "";

    /// <summary>Cached claude.ai organization id (only used with a sessionKey).</summary>
    public string? OrgId { get; set; }

    public int RefreshMinutes { get; set; } = 5;

    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeUsageTray");
    private static readonly string FilePath = Path.Combine(Dir, "config.json");

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config();
        }
        catch { /* corrupt file: start fresh */ }
        return new Config();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
