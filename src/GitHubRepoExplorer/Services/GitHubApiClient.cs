using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using GitHubRepoExplorer.Config;
using GitHubRepoExplorer.Models;

namespace GitHubRepoExplorer.Services;

/// <summary>
/// HTTP client for GitHub REST API v3 (/users/{username} and /users/{username}/repos).
/// </summary>
public sealed partial class GitHubApiClient : IGitHubApiClient
{
    private static readonly HashSet<string> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        "updated",
        "created",
        "pushed",
        "full_name"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly AppConfig _config;

    public GitHubApiClient(HttpClient httpClient, AppConfig config)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    public async Task<(GitHubUserDto User, List<GitHubRepoDto> Repos)> FetchUserWithReposAsync(
        string username,
        string sort = "updated",
        int limit = 20,
        CancellationToken ct = default)
    {
        var normalizedUsername = (username ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalizedUsername) ||
            normalizedUsername.Length > 39 ||
            !GitHubUsernameRegex().IsMatch(normalizedUsername))
        {
            throw new ApiException(
                400,
                "INVALID_INPUT",
                "Некоректний GitHub username. Дозволені лише латинські літери, цифри та дефіс (1–39 символів).");
        }

        var normalizedSort = AllowedSorts.Contains(sort ?? string.Empty)
            ? sort!.ToLowerInvariant()
            : "updated";
        var clampedLimit = Math.Clamp(limit, 1, 50);

        var escapedUser = Uri.EscapeDataString(normalizedUsername);
        var userUrl = $"{_config.GitHubApiBaseUrl}/users/{escapedUser}";
        var reposUrl = $"{_config.GitHubApiBaseUrl}/users/{escapedUser}/repos?sort={normalizedSort}&per_page={clampedLimit}";

        var user = await SendAndDeserializeAsync<GitHubUserDto>(userUrl, normalizedUsername, ct);
        var repos = await SendAndDeserializeAsync<List<GitHubRepoDto>>(reposUrl, normalizedUsername, ct);

        return (user, repos);
    }

    private async Task<T> SendAndDeserializeAsync<T>(string url, string username, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("GitHubRepoExplorer/1.0");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        if (!string.IsNullOrWhiteSpace(_config.GitHubToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _config.GitHubToken);
        }

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ApiException(
                503,
                "NETWORK_ERROR",
                "Не вдалося з'єднатися з GitHub API. Перевірте підключення до мережі.",
                ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(
                504,
                "TIMEOUT",
                "Перевищено час очікування відповіді від GitHub API.",
                ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                throw MapHttpError(response.StatusCode, username);
            }

            if (string.IsNullOrWhiteSpace(body))
            {
                throw new ApiException(
                    502,
                    "INVALID_RESPONSE",
                    "GitHub API повернув порожню відповідь.");
            }

            try
            {
                var parsed = JsonSerializer.Deserialize<T>(body, JsonOptions);
                if (parsed is null)
                {
                    throw new ApiException(
                        502,
                        "INVALID_RESPONSE",
                        "Не вдалося розібрати JSON-відповідь від GitHub API.");
                }

                return parsed;
            }
            catch (JsonException ex)
            {
                throw new ApiException(
                    502,
                    "INVALID_RESPONSE",
                    "Отримано некоректний JSON від GitHub API.",
                    ex);
            }
        }
    }

    private static ApiException MapHttpError(HttpStatusCode statusCode, string username)
    {
        var code = (int)statusCode;
        return statusCode switch
        {
            HttpStatusCode.NotFound => new ApiException(
                404,
                "NOT_FOUND",
                $"Користувача '{username}' не знайдено на GitHub."),
            HttpStatusCode.Unauthorized => new ApiException(
                401,
                "UNAUTHORIZED",
                "Невалідний або прострочений GITHUB_TOKEN (401 Unauthorized)."),
            HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => new ApiException(
                code,
                "RATE_LIMITED",
                $"Перевищено ліміт запитів GitHub API ({code}). Спробуйте пізніше або додайте GITHUB_TOKEN."),
            _ => new ApiException(
                code,
                "UPSTREAM_ERROR",
                $"GitHub API повернув помилку HTTP {code}.")
        };
    }

    [GeneratedRegex("^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,37}[a-zA-Z0-9])?$", RegexOptions.Compiled)]
    private static partial Regex GitHubUsernameRegex();
}
