using GitHubRepoExplorer.Data;
using GitHubRepoExplorer.Models;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GitHubRepoExplorer.Tests;

public sealed class SqliteRepositoryTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteRepository _repo;

    public SqliteRepositoryTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"gh_explorer_test_{Guid.NewGuid():N}.db");
        _repo = new SqliteRepository(_dbPath);
        _repo.InitializeDatabase();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    [Fact]
    public void SaveAndQueryWithJoin_ReturnsLinkedUserAndRepositories()
    {
        var user = CreateUser(101, "octocat", "The Octocat");
        var repos = new List<GitHubRepoDto>
        {
            CreateRepo(1001, "Hello-World", "C#", 42),
            CreateRepo(1002, "Spoon-Knife", "HTML", 15)
        };

        var saveResult = _repo.SaveUserAndRepos(user, repos);
        var saved = _repo.GetSavedRepositories();

        Assert.True(saveResult.UserCreated);
        Assert.Equal(2, saveResult.ReposInserted);
        Assert.Equal(0, saveResult.ReposUpdated);

        Assert.Equal(2, saved.Count);
        Assert.Equal("Hello-World", saved[0].Name);
        Assert.Equal("octocat", saved[0].OwnerLogin);
        Assert.Equal("The Octocat", saved[0].OwnerName);
        Assert.Equal(42, saved[0].Stars);
    }

    [Fact]
    public void ForeignKeyEnforcement_InsertRepoWithMissingUser_ThrowsSqliteException()
    {
        using var conn = _repo.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO repositories (github_repo_id, user_id, name, stars, forks)
            VALUES (999999, 123456, 'orphan-repo', 0, 0);
            """;

        Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
    }

    [Fact]
    public void Deduplication_SavingSameUserAndReposTwice_CreatesNoDuplicatesAndUpdatesMetrics()
    {
        var user = CreateUser(202, "dotnet", ".NET Platform");
        var firstRepos = new List<GitHubRepoDto>
        {
            CreateRepo(2001, "runtime", "C#", 100),
            CreateRepo(2002, "aspnetcore", "C#", 200)
        };

        var firstSave = _repo.SaveUserAndRepos(user, firstRepos);

        var updatedRepos = new List<GitHubRepoDto>
        {
            CreateRepo(2001, "runtime", "C#", 155),
            CreateRepo(2002, "aspnetcore", "C#", 210)
        };

        var secondSave = _repo.SaveUserAndRepos(user, updatedRepos);
        var summary = _repo.GetUsersSummary();
        var saved = _repo.GetSavedRepositories(userLogin: "dotnet");

        Assert.True(firstSave.UserCreated);
        Assert.False(secondSave.UserCreated);
        Assert.Equal(0, secondSave.ReposInserted);
        Assert.Equal(2, secondSave.ReposUpdated);

        Assert.Single(summary);
        Assert.Equal(2, summary[0].SavedReposCount);
        Assert.Equal(365, summary[0].TotalStars);
        Assert.Equal(2, saved.Count);
        Assert.Equal(210, saved[0].Stars);
    }

    [Fact]
    public void ParameterizedQueries_SqlInjectionPayloads_DoNotBypassFiltersOrCorruptTable()
    {
        var user = CreateUser(303, "alice", "Alice");
        var repos = new List<GitHubRepoDto>
        {
            CreateRepo(3001, "demo-app", "C#", 10)
        };
        _repo.SaveUserAndRepos(user, repos);

        const string payload = "' OR '1'='1";

        Assert.Empty(_repo.GetSavedRepositories(userLogin: payload));
        Assert.Empty(_repo.GetSavedRepositories(language: payload));
        Assert.Empty(_repo.GetSavedRepositories(search: payload));

        Assert.Single(_repo.GetSavedRepositories());
    }

    [Fact]
    public void DeleteUser_CascadesToChildRepositories()
    {
        var user = CreateUser(404, "torvalds", "Linus Torvalds");
        var repos = new List<GitHubRepoDto>
        {
            CreateRepo(4001, "linux", "C", 180000)
        };
        var saveResult = _repo.SaveUserAndRepos(user, repos);

        var deleted = _repo.DeleteUser(saveResult.UserId);

        Assert.True(deleted);
        Assert.Empty(_repo.GetUsersSummary());
        Assert.Empty(_repo.GetSavedRepositories());
    }

    [Fact]
    public void GetUsersSummary_UsesLeftJoinAndIncludesUsersWithZeroRepos()
    {
        var user = CreateUser(505, "emptyuser", "Empty User");
        _repo.SaveUserAndRepos(user, []);

        var summary = _repo.GetUsersSummary();

        Assert.Single(summary);
        Assert.Equal("emptyuser", summary[0].Login);
        Assert.Equal(0, summary[0].SavedReposCount);
        Assert.Equal(0, summary[0].TotalStars);
    }

    private static GitHubUserDto CreateUser(long id, string login, string name) => new()
    {
        Id = id,
        Login = login,
        Name = name,
        Followers = 10,
        PublicRepos = 1
    };

    private static GitHubRepoDto CreateRepo(long id, string name, string language, int stars) => new()
    {
        Id = id,
        Name = name,
        Description = $"Description for {name}",
        Language = language,
        Stars = stars,
        Forks = 3,
        HtmlUrl = $"https://github.com/test/{name}",
        UpdatedAt = "2026-01-10T00:00:00Z"
    };
}
