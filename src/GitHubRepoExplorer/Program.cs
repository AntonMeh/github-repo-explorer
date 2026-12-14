using GitHubRepoExplorer.Config;
using GitHubRepoExplorer.Data;
using GitHubRepoExplorer.Services;
using GitHubRepoExplorer.Web;

var config = AppConfig.Load();

var repository = new SqliteRepository(config.DbPath);
repository.InitializeDatabase();

using var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(config.HttpTimeoutSeconds)
};

var apiClient = new GitHubApiClient(httpClient, config);
using var server = new AppWebServer(config.AppUrl, apiClient, repository);

using var shutdownCts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdownCts.Cancel();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => shutdownCts.Cancel();

Console.WriteLine("==================================================");
Console.WriteLine("  GitHub Repo Explorer (C# + REST + SQLite GUI)");
Console.WriteLine("==================================================");
Console.WriteLine($"  Web GUI:   {server.BaseUrl}");
Console.WriteLine($"  SQLite DB: {Path.GetFullPath(config.DbPath)}");
Console.WriteLine($"  API Base:  {config.GitHubApiBaseUrl}");
Console.WriteLine($"  Token:     {(string.IsNullOrWhiteSpace(config.GitHubToken) ? "не задано (публічний ліміт 60 запитів/год)" : "налаштовано через змінну середовища")}");
Console.WriteLine("  Натисніть Ctrl+C для завершення роботи.");
Console.WriteLine("==================================================");

await server.RunAsync(shutdownCts.Token);
