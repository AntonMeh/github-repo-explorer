using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using GitHubRepoExplorer.Data;
using GitHubRepoExplorer.Models;
using GitHubRepoExplorer.Services;
using GitHubRepoExplorer.Web;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GitHubRepoExplorer.Tests;

public sealed class WebServerIntegrationTests : IAsyncLifetime
{
    private readonly string _dbPath;
    private readonly SqliteRepository _repository;
    private readonly AppWebServer _server;
    private readonly HttpClient _client = new();

    public WebServerIntegrationTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"gh_explorer_web_{Guid.NewGuid():N}.db");
        _repository = new SqliteRepository(_dbPath);
        _repository.InitializeDatabase();

        var port = GetFreePort();
        var baseUrl = $"http://localhost:{port}/";
        _server = new AppWebServer(baseUrl, new FakeGitHubApiClient(), _repository);
    }

    public Task InitializeAsync()
    {
        _server.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync();
        _server.Dispose();
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    [Fact]
    public async Task GetRoot_ReturnsHtmlGui()
    {
        var resp = await _client.GetAsync(_server.BaseUrl);
        var html = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("GitHub Repo Explorer", html);
    }

    [Fact]
    public async Task GetHealth_ReturnsOkJson()
    {
        var resp = await _client.GetAsync($"{_server.BaseUrl}api/health");
        var body = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("\"status\":\"ok\"", body);
    }

    [Fact]
    public async Task SearchAndDatabaseEndpoints_SaveDeduplicateAndReturnJoinedData()
    {
        var firstResp = await _client.GetAsync($"{_server.BaseUrl}api/search?username=octocat&limit=5");
        var firstJson = await firstResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);

        using (var doc = JsonDocument.Parse(firstJson))
        {
            var saveResult = doc.RootElement.GetProperty("saveResult");
            Assert.True(saveResult.GetProperty("userCreated").GetBoolean());
            Assert.Equal(2, saveResult.GetProperty("reposInserted").GetInt32());
        }

        var secondResp = await _client.GetAsync($"{_server.BaseUrl}api/search?username=octocat&limit=5");
        var secondJson = await secondResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, secondResp.StatusCode);

        using (var doc = JsonDocument.Parse(secondJson))
        {
            var saveResult = doc.RootElement.GetProperty("saveResult");
            Assert.False(saveResult.GetProperty("userCreated").GetBoolean());
            Assert.Equal(0, saveResult.GetProperty("reposInserted").GetInt32());
            Assert.Equal(2, saveResult.GetProperty("reposUpdated").GetInt32());
        }

        var dbResp = await _client.GetAsync($"{_server.BaseUrl}api/db/repos?user=octocat");
        var dbJson = await dbResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, dbResp.StatusCode);

        using (var doc = JsonDocument.Parse(dbJson))
        {
            Assert.Equal(2, doc.RootElement.GetProperty("count").GetInt32());
            var firstRepo = doc.RootElement.GetProperty("repositories")[0];
            Assert.Equal("octocat", firstRepo.GetProperty("ownerLogin").GetString());
        }
    }

    [Fact]
    public async Task SearchMissingUser_Returns404JsonError()
    {
        var resp = await _client.GetAsync($"{_server.BaseUrl}api/search?username=missing");
        var body = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("NOT_FOUND", body);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class FakeGitHubApiClient : IGitHubApiClient
    {
        public Task<(GitHubUserDto User, List<GitHubRepoDto> Repos)> FetchUserWithReposAsync(
            string username,
            string sort = "updated",
            int limit = 20,
            CancellationToken ct = default)
        {
            if (string.Equals(username, "missing", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApiException(404, "NOT_FOUND", "User not found.");
            }

            var user = new GitHubUserDto
            {
                Id = 583231,
                Login = "octocat",
                Name = "The Octocat",
                Followers = 1000,
                PublicRepos = 2
            };

            var repos = new List<GitHubRepoDto>
            {
                new() { Id = 1, Name = "Hello-World", Language = "C#", Stars = 50, Forks = 10 },
                new() { Id = 2, Name = "Spoon-Knife", Language = "HTML", Stars = 20, Forks = 5 }
            };

            return Task.FromResult((user, repos));
        }
    }
}
