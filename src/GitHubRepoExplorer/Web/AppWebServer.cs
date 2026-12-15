using System.Net;
using System.Text;
using System.Text.Json;
using GitHubRepoExplorer.Data;
using GitHubRepoExplorer.Models;
using GitHubRepoExplorer.Services;

namespace GitHubRepoExplorer.Web;

/// <summary>
/// Lightweight cross-platform HTTP server built on HttpListener.
/// Serves the static Web GUI and JSON REST endpoints for GitHub search and SQLite queries.
/// </summary>
public sealed class AppWebServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly HttpListener _listener = new();
    private readonly IGitHubApiClient _apiClient;
    private readonly SqliteRepository _repository;
    private readonly string _wwwrootPath;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;

    public string BaseUrl { get; }

    public AppWebServer(
        string baseUrl,
        IGitHubApiClient apiClient,
        SqliteRepository repository,
        string? wwwrootPath = null)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new ArgumentException("Base URL cannot be empty.", nameof(baseUrl));
        }

        BaseUrl = baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
        _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _wwwrootPath = wwwrootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");

        _listener.Prefixes.Add(BaseUrl);
    }

    /// <summary>
    /// Starts the HTTP listener and begins accepting requests in the background.
    /// </summary>
    public void Start()
    {
        if (_listenTask is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _listener.Start();
        _listenTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    /// <summary>
    /// Starts the server and waits until the provided cancellation token is signaled.
    /// </summary>
    public async Task RunAsync(CancellationToken ct)
    {
        Start();
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown requested.
        }
        finally
        {
            await StopAsync();
        }
    }

    /// <summary>
    /// Stops the HTTP listener gracefully.
    /// </summary>
    public async Task StopAsync()
    {
        if (_cts is null)
        {
            return;
        }

        await _cts.CancelAsync();
        if (_listener.IsListening)
        {
            _listener.Stop();
        }

        if (_listenTask is not null)
        {
            try
            {
                await _listenTask;
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        if (_listener.IsListening)
        {
            _listener.Stop();
        }
        _listener.Close();
        _cts?.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (HttpListenerException) when (ct.IsCancellationRequested || !_listener.IsListening)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleRequestSafeAsync(context, ct), ct);
        }
    }

    private async Task HandleRequestSafeAsync(HttpListenerContext context, CancellationToken ct)
    {
        try
        {
            await RouteRequestAsync(context, ct);
        }
        catch (ApiException ex)
        {
            await WriteJsonAsync(context.Response, ex.StatusCode, new
            {
                error = ex.Message,
                code = ex.ErrorCode
            });
        }
        catch (Exception)
        {
            await WriteJsonAsync(context.Response, 500, new
            {
                error = "Внутрішня помилка сервера.",
                code = "INTERNAL_ERROR"
            });
        }
        finally
        {
            try
            {
                context.Response.OutputStream.Close();
            }
            catch
            {
                // Client disconnected before response stream closed.
            }
        }
    }

    private async Task RouteRequestAsync(HttpListenerContext context, CancellationToken ct)
    {
        var method = context.Request.HttpMethod.ToUpperInvariant();
        var path = context.Request.Url?.AbsolutePath ?? "/";
        var query = ParseQueryString(context.Request.Url?.Query);

        if (method == "GET" && (path == "/" || path == "/index.html"))
        {
            await ServeStaticFileAsync(context.Response, "index.html", "text/html; charset=utf-8");
            return;
        }

        if (method == "GET" && path == "/styles.css")
        {
            await ServeStaticFileAsync(context.Response, "styles.css", "text/css; charset=utf-8");
            return;
        }

        if (method == "GET" && path == "/app.js")
        {
            await ServeStaticFileAsync(context.Response, "app.js", "application/javascript; charset=utf-8");
            return;
        }

        if (method == "GET" && path == "/api/health")
        {
            await WriteJsonAsync(context.Response, 200, new { status = "ok" });
            return;
        }

        if (method == "GET" && path == "/api/search")
        {
            query.TryGetValue("username", out var username);
            query.TryGetValue("sort", out var sort);
            var limit = 20;
            if (query.TryGetValue("limit", out var rawLimit) && int.TryParse(rawLimit, out var parsedLimit))
            {
                limit = parsedLimit;
            }

            var (user, repos) = await _apiClient.FetchUserWithReposAsync(
                username ?? string.Empty,
                sort ?? "updated",
                limit,
                ct);

            var saveResult = _repository.SaveUserAndRepos(user, repos);

            var payload = new FetchAndSaveResponse
            {
                User = user,
                Repositories = repos,
                SaveResult = saveResult,
                EmptyReposNotice = repos.Count == 0
                    ? $"У користувача '{user.Login}' немає публічних репозиторіїв."
                    : null
            };

            await WriteJsonAsync(context.Response, 200, payload);
            return;
        }

        if (method == "GET" && path == "/api/db/summary")
        {
            var users = _repository.GetUsersSummary();
            var totalRepos = users.Sum(u => u.SavedReposCount);
            await WriteJsonAsync(context.Response, 200, new
            {
                users,
                totalUsers = users.Count,
                totalRepos
            });
            return;
        }

        if (method == "GET" && path == "/api/db/repos")
        {
            query.TryGetValue("user", out var user);
            query.TryGetValue("language", out var language);
            query.TryGetValue("search", out var search);

            var repos = _repository.GetSavedRepositories(user, language, search);
            await WriteJsonAsync(context.Response, 200, new
            {
                repositories = repos,
                count = repos.Count
            });
            return;
        }

        if (method == "DELETE" && path.StartsWith("/api/db/users/", StringComparison.Ordinal))
        {
            var idSegment = path["/api/db/users/".Length..];
            if (!long.TryParse(idSegment, out var userId) || userId <= 0)
            {
                await WriteJsonAsync(context.Response, 400, new
                {
                    error = "Некоректний ID користувача.",
                    code = "INVALID_ID"
                });
                return;
            }

            var deleted = _repository.DeleteUser(userId);
            if (!deleted)
            {
                await WriteJsonAsync(context.Response, 404, new
                {
                    error = "Користувача не знайдено в базі даних.",
                    code = "NOT_FOUND"
                });
                return;
            }

            await WriteJsonAsync(context.Response, 200, new { deleted = true, id = userId });
            return;
        }

        await WriteJsonAsync(context.Response, 404, new
        {
            error = "Маршрут не знайдено.",
            code = "NOT_FOUND"
        });
    }

    private async Task ServeStaticFileAsync(HttpListenerResponse response, string fileName, string contentType)
    {
        var fullPath = Path.Combine(_wwwrootPath, fileName);
        if (!File.Exists(fullPath))
        {
            await WriteJsonAsync(response, 404, new
            {
                error = $"Статичний файл '{fileName}' не знайдено.",
                code = "STATIC_NOT_FOUND"
            });
            return;
        }

        var bytes = await File.ReadAllBytesAsync(fullPath);
        response.StatusCode = 200;
        response.ContentType = contentType;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
    }

    private static async Task WriteJsonAsync<T>(HttpListenerResponse response, int statusCode, T payload)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
    }

    private static Dictionary<string, string> ParseQueryString(string? rawQuery)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(rawQuery))
        {
            return result;
        }

        var trimmed = rawQuery.StartsWith('?') ? rawQuery[1..] : rawQuery;
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx < 0)
            {
                var keyOnly = DecodeComponent(pair);
                if (!string.IsNullOrEmpty(keyOnly))
                {
                    result[keyOnly] = string.Empty;
                }
                continue;
            }

            var key = DecodeComponent(pair[..idx]);
            var val = DecodeComponent(pair[(idx + 1)..]);
            if (!string.IsNullOrEmpty(key))
            {
                result[key] = val;
            }
        }

        return result;
    }

    private static string DecodeComponent(string component)
    {
        return Uri.UnescapeDataString(component.Replace('+', ' '));
    }
}
