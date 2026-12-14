using GitHubRepoExplorer.Models;
using Microsoft.Data.Sqlite;

namespace GitHubRepoExplorer.Data;

/// <summary>
/// SQLite persistence layer managing two FK-related tables (github_users and repositories).
/// All SQL commands are strictly parameterized and enforce foreign keys.
/// </summary>
public sealed class SqliteRepository
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    public SqliteRepository(string dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            throw new ArgumentException("Database path cannot be empty.", nameof(dbPath));
        }

        _dbPath = dbPath;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    /// <summary>
    /// Opens a SQLite connection and enables foreign key constraint enforcement.
    /// </summary>
    public SqliteConnection OpenConnection()
    {
        if (!string.Equals(_dbPath, ":memory:", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA foreign_keys = ON;";
        pragmaCmd.ExecuteNonQuery();

        return connection;
    }

    /// <summary>
    /// Creates the github_users and repositories tables and indexes if they do not exist.
    /// </summary>
    public void InitializeDatabase()
    {
        using var connection = OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS github_users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                github_id INTEGER NOT NULL UNIQUE,
                login TEXT NOT NULL UNIQUE COLLATE NOCASE,
                name TEXT,
                bio TEXT,
                location TEXT,
                followers INTEGER NOT NULL DEFAULT 0,
                public_repos INTEGER NOT NULL DEFAULT 0,
                avatar_url TEXT,
                html_url TEXT,
                fetched_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS repositories (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                github_repo_id INTEGER NOT NULL UNIQUE,
                user_id INTEGER NOT NULL,
                name TEXT NOT NULL,
                description TEXT,
                language TEXT,
                stars INTEGER NOT NULL DEFAULT 0,
                forks INTEGER NOT NULL DEFAULT 0,
                html_url TEXT,
                updated_at TEXT,
                FOREIGN KEY (user_id) REFERENCES github_users(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_repositories_user_id ON repositories(user_id);
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Saves or updates a GitHub user and their repositories inside a single transaction without duplicates.
    /// </summary>
    public SaveResult SaveUserAndRepos(GitHubUserDto user, IReadOnlyList<GitHubRepoDto> repos)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(repos);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        var userExisted = UserExistsByGitHubId(connection, transaction, user.Id);
        var fetchedAt = DateTimeOffset.UtcNow.ToString("O");

        using (var upsertUserCmd = connection.CreateCommand())
        {
            upsertUserCmd.Transaction = transaction;
            upsertUserCmd.CommandText = """
                INSERT INTO github_users (
                    github_id, login, name, bio, location, followers, public_repos, avatar_url, html_url, fetched_at
                )
                VALUES (
                    $githubId, $login, $name, $bio, $location, $followers, $publicRepos, $avatarUrl, $htmlUrl, $fetchedAt
                )
                ON CONFLICT(github_id) DO UPDATE SET
                    login = excluded.login,
                    name = excluded.name,
                    bio = excluded.bio,
                    location = excluded.location,
                    followers = excluded.followers,
                    public_repos = excluded.public_repos,
                    avatar_url = excluded.avatar_url,
                    html_url = excluded.html_url,
                    fetched_at = excluded.fetched_at;
                """;
            upsertUserCmd.Parameters.AddWithValue("$githubId", user.Id);
            upsertUserCmd.Parameters.AddWithValue("$login", user.Login);
            upsertUserCmd.Parameters.AddWithValue("$name", (object?)user.Name ?? DBNull.Value);
            upsertUserCmd.Parameters.AddWithValue("$bio", (object?)user.Bio ?? DBNull.Value);
            upsertUserCmd.Parameters.AddWithValue("$location", (object?)user.Location ?? DBNull.Value);
            upsertUserCmd.Parameters.AddWithValue("$followers", user.Followers);
            upsertUserCmd.Parameters.AddWithValue("$publicRepos", user.PublicRepos);
            upsertUserCmd.Parameters.AddWithValue("$avatarUrl", (object?)user.AvatarUrl ?? DBNull.Value);
            upsertUserCmd.Parameters.AddWithValue("$htmlUrl", (object?)user.HtmlUrl ?? DBNull.Value);
            upsertUserCmd.Parameters.AddWithValue("$fetchedAt", fetchedAt);
            upsertUserCmd.ExecuteNonQuery();
        }

        long userId;
        using (var selectUserIdCmd = connection.CreateCommand())
        {
            selectUserIdCmd.Transaction = transaction;
            selectUserIdCmd.CommandText = "SELECT id FROM github_users WHERE github_id = $githubId;";
            selectUserIdCmd.Parameters.AddWithValue("$githubId", user.Id);
            userId = Convert.ToInt64(selectUserIdCmd.ExecuteScalar());
        }

        var reposInserted = 0;
        var reposUpdated = 0;

        foreach (var repo in repos)
        {
            var repoExisted = RepoExistsByGitHubId(connection, transaction, repo.Id);

            using var upsertRepoCmd = connection.CreateCommand();
            upsertRepoCmd.Transaction = transaction;
            upsertRepoCmd.CommandText = """
                INSERT INTO repositories (
                    github_repo_id, user_id, name, description, language, stars, forks, html_url, updated_at
                )
                VALUES (
                    $githubRepoId, $userId, $name, $description, $language, $stars, $forks, $htmlUrl, $updatedAt
                )
                ON CONFLICT(github_repo_id) DO UPDATE SET
                    user_id = excluded.user_id,
                    name = excluded.name,
                    description = excluded.description,
                    language = excluded.language,
                    stars = excluded.stars,
                    forks = excluded.forks,
                    html_url = excluded.html_url,
                    updated_at = excluded.updated_at;
                """;
            upsertRepoCmd.Parameters.AddWithValue("$githubRepoId", repo.Id);
            upsertRepoCmd.Parameters.AddWithValue("$userId", userId);
            upsertRepoCmd.Parameters.AddWithValue("$name", repo.Name);
            upsertRepoCmd.Parameters.AddWithValue("$description", (object?)repo.Description ?? DBNull.Value);
            upsertRepoCmd.Parameters.AddWithValue("$language", (object?)repo.Language ?? DBNull.Value);
            upsertRepoCmd.Parameters.AddWithValue("$stars", repo.Stars);
            upsertRepoCmd.Parameters.AddWithValue("$forks", repo.Forks);
            upsertRepoCmd.Parameters.AddWithValue("$htmlUrl", (object?)repo.HtmlUrl ?? DBNull.Value);
            upsertRepoCmd.Parameters.AddWithValue("$updatedAt", (object?)repo.UpdatedAt ?? DBNull.Value);
            upsertRepoCmd.ExecuteNonQuery();

            if (repoExisted)
            {
                reposUpdated++;
            }
            else
            {
                reposInserted++;
            }
        }

        transaction.Commit();

        return new SaveResult
        {
            UserId = userId,
            UserCreated = !userExisted,
            ReposInserted = reposInserted,
            ReposUpdated = reposUpdated
        };
    }

    /// <summary>
    /// Returns all saved users along with repository counts and total star sums via LEFT JOIN.
    /// </summary>
    public List<UserSummaryRecord> GetUsersSummary()
    {
        using var connection = OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT
                u.id,
                u.github_id,
                u.login,
                u.name,
                u.location,
                u.followers,
                u.public_repos,
                u.avatar_url,
                u.html_url,
                u.fetched_at,
                COUNT(r.id) AS saved_repos_count,
                COALESCE(SUM(r.stars), 0) AS total_stars
            FROM github_users u
            LEFT JOIN repositories r ON r.user_id = u.id
            GROUP BY u.id
            ORDER BY u.fetched_at DESC, u.id DESC;
            """;

        var results = new List<UserSummaryRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new UserSummaryRecord
            {
                Id = reader.GetInt64(0),
                GitHubId = reader.GetInt64(1),
                Login = reader.GetString(2),
                Name = reader.IsDBNull(3) ? null : reader.GetString(3),
                Location = reader.IsDBNull(4) ? null : reader.GetString(4),
                Followers = reader.GetInt32(5),
                PublicRepos = reader.GetInt32(6),
                AvatarUrl = reader.IsDBNull(7) ? null : reader.GetString(7),
                HtmlUrl = reader.IsDBNull(8) ? null : reader.GetString(8),
                FetchedAt = reader.GetString(9),
                SavedReposCount = reader.GetInt32(10),
                TotalStars = reader.GetInt64(11)
            });
        }

        return results;
    }

    /// <summary>
    /// Returns saved repositories joined with owner info from github_users, with optional filters.
    /// </summary>
    public List<SavedRepoWithUserRecord> GetSavedRepositories(
        string? userLogin = null,
        string? language = null,
        string? search = null)
    {
        using var connection = OpenConnection();
        using var cmd = connection.CreateCommand();

        var conditions = new List<string>();

        if (!string.IsNullOrWhiteSpace(userLogin))
        {
            conditions.Add("LOWER(u.login) = LOWER($login)");
            cmd.Parameters.AddWithValue("$login", userLogin.Trim());
        }

        if (!string.IsNullOrWhiteSpace(language))
        {
            conditions.Add("LOWER(r.language) = LOWER($language)");
            cmd.Parameters.AddWithValue("$language", language.Trim());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var escapedSearch = EscapeLikePattern(search.Trim());
            conditions.Add("(r.name LIKE $search ESCAPE '\\' OR COALESCE(r.description, '') LIKE $search ESCAPE '\\')");
            cmd.Parameters.AddWithValue("$search", $"%{escapedSearch}%");
        }

        var whereClause = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : string.Empty;

        cmd.CommandText = $"""
            SELECT
                r.id,
                r.github_repo_id,
                r.user_id,
                u.login,
                u.name,
                r.name,
                r.description,
                r.language,
                r.stars,
                r.forks,
                r.html_url,
                r.updated_at
            FROM repositories r
            INNER JOIN github_users u ON r.user_id = u.id
            {whereClause}
            ORDER BY r.stars DESC, r.updated_at DESC;
            """;

        var results = new List<SavedRepoWithUserRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new SavedRepoWithUserRecord
            {
                Id = reader.GetInt64(0),
                GitHubRepoId = reader.GetInt64(1),
                UserId = reader.GetInt64(2),
                OwnerLogin = reader.GetString(3),
                OwnerName = reader.IsDBNull(4) ? null : reader.GetString(4),
                Name = reader.GetString(5),
                Description = reader.IsDBNull(6) ? null : reader.GetString(6),
                Language = reader.IsDBNull(7) ? null : reader.GetString(7),
                Stars = reader.GetInt32(8),
                Forks = reader.GetInt32(9),
                HtmlUrl = reader.IsDBNull(10) ? null : reader.GetString(10),
                UpdatedAt = reader.IsDBNull(11) ? null : reader.GetString(11)
            });
        }

        return results;
    }

    /// <summary>
    /// Deletes a saved user by primary key; child repositories are removed via ON DELETE CASCADE.
    /// </summary>
    public bool DeleteUser(long id)
    {
        using var connection = OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM github_users WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static bool UserExistsByGitHubId(SqliteConnection connection, SqliteTransaction transaction, long githubId)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM github_users WHERE github_id = $githubId);";
        cmd.Parameters.AddWithValue("$githubId", githubId);
        return Convert.ToInt64(cmd.ExecuteScalar()) == 1;
    }

    private static bool RepoExistsByGitHubId(SqliteConnection connection, SqliteTransaction transaction, long githubRepoId)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM repositories WHERE github_repo_id = $githubRepoId);";
        cmd.Parameters.AddWithValue("$githubRepoId", githubRepoId);
        return Convert.ToInt64(cmd.ExecuteScalar()) == 1;
    }

    private static string EscapeLikePattern(string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }
}
