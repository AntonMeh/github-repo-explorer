using GitHubRepoExplorer.Config;
using GitHubRepoExplorer.Data;
using GitHubRepoExplorer.Services;

var config = AppConfig.Load();
var repository = new SqliteRepository(config.DbPath);
repository.InitializeDatabase();

Console.WriteLine("==================================================");
Console.WriteLine("  GitHub Repo Explorer (.NET 10 + SQLite)");
Console.WriteLine("==================================================");
Console.WriteLine($"  SQLite DB: {Path.GetFullPath(config.DbPath)}");
Console.WriteLine($"  API Base:  {config.GitHubApiBaseUrl}");
Console.WriteLine($"  Timeout:   {config.HttpTimeoutSeconds}s");
Console.WriteLine($"  Token:     {(string.IsNullOrWhiteSpace(config.GitHubToken) ? "не задано (публічний ліміт 60 запитів/год)" : "налаштовано через змінну середовища")}");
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
    var saveResult = repository.SaveUserAndRepos(user, repos);

    Console.WriteLine();
    Console.WriteLine($"Користувач: {user.Name ?? user.Login} (@{user.Login})");
    Console.WriteLine($"Локація:    {user.Location ?? "—"} | Підписників: {user.Followers} | Публічних репо: {user.PublicRepos}");
    Console.WriteLine($"SQLite:     userCreated={saveResult.UserCreated}, додано={saveResult.ReposInserted}, оновлено={saveResult.ReposUpdated}");
    Console.WriteLine();

    var savedRepos = repository.GetSavedRepositories(userLogin: user.Login);
    if (savedRepos.Count == 0)
    {
        Console.WriteLine("У БД немає збережених репозиторіїв для цього користувача.");
        return;
    }

    Console.WriteLine($"Збережені дані з БД (JOIN github_users ↔ repositories, {savedRepos.Count}):");
    foreach (var repo in savedRepos)
    {
        Console.WriteLine($"  - [{repo.OwnerLogin}] {repo.Name} ({repo.Language ?? "—"}) ★ {repo.Stars} | Forks: {repo.Forks}");
    }
}
catch (ApiException ex)
{
    Console.Error.WriteLine($"Помилка API ({ex.StatusCode} {ex.ErrorCode}): {ex.Message}");
    Environment.ExitCode = 1;
}
