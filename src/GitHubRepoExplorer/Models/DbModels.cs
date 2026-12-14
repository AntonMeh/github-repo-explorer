namespace GitHubRepoExplorer.Models;

/// <summary>
/// Represents a user row persisted in the github_users SQLite table.
/// </summary>
public sealed class SavedUserRecord
{
    public long Id { get; init; }
    public long GitHubId { get; init; }
    public string Login { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string? Bio { get; init; }
    public string? Location { get; init; }
    public int Followers { get; init; }
    public int PublicRepos { get; init; }
    public string? AvatarUrl { get; init; }
    public string? HtmlUrl { get; init; }
    public string FetchedAt { get; init; } = string.Empty;
}

/// <summary>
/// Summary row for a saved user joined with aggregated repository statistics.
/// </summary>
public sealed class UserSummaryRecord
{
    public long Id { get; init; }
    public long GitHubId { get; init; }
    public string Login { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string? Location { get; init; }
    public int Followers { get; init; }
    public int PublicRepos { get; init; }
    public string? AvatarUrl { get; init; }
    public string? HtmlUrl { get; init; }
    public string FetchedAt { get; init; } = string.Empty;
    public int SavedReposCount { get; init; }
    public long TotalStars { get; init; }
}

/// <summary>
/// Repository row joined with its owner information from github_users.
/// </summary>
public sealed class SavedRepoWithUserRecord
{
    public long Id { get; init; }
    public long GitHubRepoId { get; init; }
    public long UserId { get; init; }
    public string OwnerLogin { get; init; } = string.Empty;
    public string? OwnerName { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string? Language { get; init; }
    public int Stars { get; init; }
    public int Forks { get; init; }
    public string? HtmlUrl { get; init; }
    public string? UpdatedAt { get; init; }
}

/// <summary>
/// Result of an idempotent upsert operation into SQLite.
/// </summary>
public sealed class SaveResult
{
    public long UserId { get; init; }
    public bool UserCreated { get; init; }
    public int ReposInserted { get; init; }
    public int ReposUpdated { get; init; }
}

/// <summary>
/// Combined API response returned by GET /api/search.
/// </summary>
public sealed class FetchAndSaveResponse
{
    public GitHubUserDto User { get; init; } = new();
    public List<GitHubRepoDto> Repositories { get; init; } = [];
    public SaveResult SaveResult { get; init; } = new();
    public string? EmptyReposNotice { get; init; }
}
