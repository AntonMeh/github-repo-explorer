namespace GitHubRepoExplorer.Config;

/// <summary>
/// Application configuration loaded from environment variables and an optional .env file.
/// Secrets are never hardcoded in source code.
/// </summary>
public sealed class AppConfig
{
    public string AppUrl { get; init; } = "http://localhost:8080/";
    public string DbPath { get; init; } = "./data/app.db";
    public string GitHubApiBaseUrl { get; init; } = "https://api.github.com";
    public string? GitHubToken { get; init; }
    public int HttpTimeoutSeconds { get; init; } = 15;

    /// <summary>
    /// Loads configuration from an optional .env file and environment variables.
    /// Existing process environment variables take precedence over .env entries.
    /// </summary>
    public static AppConfig Load(string? envFilePath = null)
    {
        var resolvedEnvPath = envFilePath ?? Path.Combine(Directory.GetCurrentDirectory(), ".env");
        var envValues = LoadDotEnvFile(resolvedEnvPath);

        string? ReadSetting(string key)
        {
            var processVal = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(processVal))
            {
                return processVal.Trim();
            }

            return envValues.TryGetValue(key, out var fileVal) && !string.IsNullOrWhiteSpace(fileVal)
                ? fileVal.Trim()
                : null;
        }

        var rawUrl = ReadSetting("APP_URL") ?? "http://localhost:8080/";
        if (!rawUrl.EndsWith('/'))
        {
            rawUrl += "/";
        }

        var rawDbPath = ReadSetting("DB_PATH") ?? "./data/app.db";
        var rawApiBase = (ReadSetting("GITHUB_API_BASE_URL") ?? "https://api.github.com").TrimEnd('/');

        var token = ReadSetting("GITHUB_TOKEN");
        if (string.IsNullOrWhiteSpace(token))
        {
            token = null;
        }

        var timeout = 15;
        if (int.TryParse(ReadSetting("HTTP_TIMEOUT_SECONDS"), out var parsedTimeout) && parsedTimeout > 0)
        {
            timeout = parsedTimeout;
        }

        return new AppConfig
        {
            AppUrl = rawUrl,
            DbPath = rawDbPath,
            GitHubApiBaseUrl = rawApiBase,
            GitHubToken = token,
            HttpTimeoutSeconds = timeout
        };
    }

    private static Dictionary<string, string> LoadDotEnvFile(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path))
        {
            return values;
        }

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            var eqIndex = line.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = line[..eqIndex].Trim();
            var val = line[(eqIndex + 1)..].Trim();

            if (val.Length >= 2 &&
                ((val.StartsWith('"') && val.EndsWith('"')) || (val.StartsWith('\'') && val.EndsWith('\''))))
            {
                val = val[1..^1];
            }

            values[key] = val;
        }

        return values;
    }
}
