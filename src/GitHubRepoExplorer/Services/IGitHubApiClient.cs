using GitHubRepoExplorer.Models;

namespace GitHubRepoExplorer.Services;

/// <summary>
/// Abstraction over the external GitHub REST API client.
/// </summary>
public interface IGitHubApiClient
{
    Task<(GitHubUserDto User, List<GitHubRepoDto> Repos)> FetchUserWithReposAsync(
        string username,
        string sort = "updated",
        int limit = 20,
        CancellationToken ct = default);
}
