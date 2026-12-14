using System.Net;
using System.Text;
using GitHubRepoExplorer.Config;
using GitHubRepoExplorer.Services;
using Xunit;

namespace GitHubRepoExplorer.Tests;

public sealed class GitHubApiClientTests
{
    private const string SampleUserJson = """
        {
          "id": 583231,
          "login": "octocat",
          "name": "The Octocat",
          "bio": "GitHub mascot",
          "location": "San Francisco",
          "followers": 1000,
          "public_repos": 8,
          "avatar_url": "https://avatars.githubusercontent.com/u/583231",
          "html_url": "https://github.com/octocat"
        }
        """;

    private const string SampleReposJson = """
        [
          {
            "id": 1296269,
            "name": "Hello-World",
            "description": "My first repository on GitHub!",
            "language": "C#",
            "stargazers_count": 2500,
            "forks_count": 1200,
            "html_url": "https://github.com/octocat/Hello-World",
            "updated_at": "2026-01-15T10:00:00Z"
          }
        ]
        """;

    [Fact]
    public async Task FetchUserWithReposAsync_ValidResponse_ReturnsParsedDtosAndSendsExpectedHeaders()
    {
        var capturedRequests = new List<HttpRequestMessage>();
        var handler = new StubHttpMessageHandler(req =>
        {
            capturedRequests.Add(req);
            if (req.RequestUri!.AbsolutePath.EndsWith("/repos", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, SampleReposJson);
            }
            return JsonResponse(HttpStatusCode.OK, SampleUserJson);
        });

        var client = CreateClient(handler, token: null);

        var (user, repos) = await client.FetchUserWithReposAsync("octocat", sort: "pushed", limit: 15);

        Assert.Equal("octocat", user.Login);
        Assert.Equal(583231, user.Id);
        Assert.Single(repos);
        Assert.Equal("Hello-World", repos[0].Name);
        Assert.Equal(2500, repos[0].Stars);

        Assert.Equal(2, capturedRequests.Count);
        Assert.All(capturedRequests, r =>
        {
            Assert.NotEmpty(r.Headers.UserAgent);
            Assert.Null(r.Headers.Authorization);
        });
        Assert.Contains("sort=pushed", capturedRequests[1].RequestUri!.Query);
        Assert.Contains("per_page=15", capturedRequests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task FetchUserWithReposAsync_WithToken_SendsBearerAuthorizationHeader()
    {
        var authHeaders = new List<string?>();
        var handler = new StubHttpMessageHandler(req =>
        {
            authHeaders.Add(req.Headers.Authorization?.ToString());
            return req.RequestUri!.AbsolutePath.EndsWith("/repos", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, "[]")
                : JsonResponse(HttpStatusCode.OK, SampleUserJson);
        });

        var client = CreateClient(handler, token: "ghp_secret_test_token");

        await client.FetchUserWithReposAsync("octocat");

        Assert.All(authHeaders, h => Assert.Equal("Bearer ghp_secret_test_token", h));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("invalid user!")]
    [InlineData("-leading-dash")]
    public async Task FetchUserWithReposAsync_InvalidUsername_ThrowsInvalidInput(string username)
    {
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, SampleUserJson));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync(username));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_INPUT", ex.ErrorCode);
    }

    [Fact]
    public async Task FetchUserWithReposAsync_Http404_ThrowsNotFound()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(HttpStatusCode.NotFound, """{"message":"Not Found"}"""));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync("missing-user"));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("NOT_FOUND", ex.ErrorCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, 403)]
    [InlineData(HttpStatusCode.TooManyRequests, 429)]
    public async Task FetchUserWithReposAsync_RateLimited_ThrowsRateLimited(HttpStatusCode status, int expectedCode)
    {
        var handler = new StubHttpMessageHandler(_ => JsonResponse(status, """{"message":"rate limit"}"""));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync("octocat"));

        Assert.Equal(expectedCode, ex.StatusCode);
        Assert.Equal("RATE_LIMITED", ex.ErrorCode);
    }

    [Fact]
    public async Task FetchUserWithReposAsync_Http500_ThrowsUpstreamError()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(HttpStatusCode.InternalServerError, """{"message":"server error"}"""));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync("octocat"));

        Assert.Equal(500, ex.StatusCode);
        Assert.Equal("UPSTREAM_ERROR", ex.ErrorCode);
    }

    [Fact]
    public async Task FetchUserWithReposAsync_NetworkFailure_ThrowsNetworkError()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("DNS failure"));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync("octocat"));

        Assert.Equal(503, ex.StatusCode);
        Assert.Equal("NETWORK_ERROR", ex.ErrorCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not-valid-json")]
    public async Task FetchUserWithReposAsync_EmptyOrMalformedJson_ThrowsInvalidResponse(string body)
    {
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, body));
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.FetchUserWithReposAsync("octocat"));

        Assert.Equal(502, ex.StatusCode);
        Assert.Equal("INVALID_RESPONSE", ex.ErrorCode);
    }

    [Fact]
    public async Task FetchUserWithReposAsync_UserWithEmptyReposArray_ReturnsEmptyList()
    {
        var handler = new StubHttpMessageHandler(req =>
            req.RequestUri!.AbsolutePath.EndsWith("/repos", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, "[]")
                : JsonResponse(HttpStatusCode.OK, SampleUserJson));

        var client = CreateClient(handler);

        var (user, repos) = await client.FetchUserWithReposAsync("octocat");

        Assert.Equal("octocat", user.Login);
        Assert.Empty(repos);
    }

    private static GitHubApiClient CreateClient(HttpMessageHandler handler, string? token = null)
    {
        var httpClient = new HttpClient(handler);
        var config = new AppConfig
        {
            GitHubApiBaseUrl = "https://api.github.com",
            GitHubToken = token
        };
        return new GitHubApiClient(httpClient, config);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(responder(request));
        }
    }
}
