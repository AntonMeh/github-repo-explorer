using GitHubRepoExplorer.Config;
using GitHubRepoExplorer.Services;

var config = AppConfig.Load();

Console.WriteLine("==================================================");
Console.WriteLine("  GitHub Repo Explorer (.NET 10)");
Console.WriteLine("==================================================");
Console.WriteLine($"  API Base: {config.GitHubApiBaseUrl}");
Console.WriteLine($"  Timeout:  {config.HttpTimeoutSeconds}s");
Console.WriteLine($"  Token:    {(string.IsNullOrWhiteSpace(config.GitHubToken) ? "не задано (публічний ліміт 60 запитів/год)" : "налаштовано через змінну середовища")}");
Console.WriteLine("==================================================");

var username = args.Length > 0 ? args[0] : string.Empty;
if (string.IsNullOrWhiteSpace(username))
{
    if (!Console.IsInputRedirected)
    {
        Console.Write("Введіть GitHub username (Enter = octocat): ");
        username = Console.ReadLine()?.Trim() ?? string.Empty;
    }

    if (string.IsNullOrWhiteSpace(username))
    {
        username = "octocat";
    }
}

var sort = args.Length > 1 ? args[1] : "updated";
var limit = args.Length > 2 && int.TryParse(args[2], out var parsedLimit) ? parsedLimit : 10;

using var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(config.HttpTimeoutSeconds)
};

var apiClient = new GitHubApiClient(httpClient, config);

try
{
    var (user, repos) = await apiClient.FetchUserWithReposAsync(username, sort, limit);

    Console.WriteLine();
    Console.WriteLine($"Користувач: {user.Name ?? user.Login} (@{user.Login})");
    Console.WriteLine($"Локація:    {user.Location ?? "—"} | Підписників: {user.Followers} | Публічних репо: {user.PublicRepos}");
    Console.WriteLine();

    if (repos.Count == 0)
    {
        Console.WriteLine("У користувача немає публічних репозиторіїв.");
        return;
    }

    Console.WriteLine($"Знайдено репозиторіїв ({repos.Count}, sort={sort}):");
    foreach (var repo in repos)
    {
        Console.WriteLine($"  - {repo.Name} [{repo.Language ?? "—"}] ★ {repo.Stars} | Forks: {repo.Forks}");
    }
}
catch (ApiException ex)
{
    Console.Error.WriteLine($"Помилка API ({ex.StatusCode} {ex.ErrorCode}): {ex.Message}");
    Environment.ExitCode = 1;
}
