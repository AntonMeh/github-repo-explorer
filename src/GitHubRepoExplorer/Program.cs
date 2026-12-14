using GitHubRepoExplorer.Config;

var config = AppConfig.Load();

Console.WriteLine("==================================================");
Console.WriteLine("  GitHub Repo Explorer (.NET 10)");
Console.WriteLine("==================================================");
Console.WriteLine($"  API Base: {config.GitHubApiBaseUrl}");
Console.WriteLine($"  Timeout:  {config.HttpTimeoutSeconds}s");
Console.WriteLine($"  Token:    {(string.IsNullOrWhiteSpace(config.GitHubToken) ? "не задано (публічний ліміт 60 запитів/год)" : "налаштовано через змінну середовища")}");
Console.WriteLine("==================================================");
