namespace GitHubRepoExplorer.Services;

/// <summary>
/// Exception representing an API validation, transport, or upstream error with an HTTP status code.
/// </summary>
public sealed class ApiException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }

    public ApiException(int statusCode, string errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }
}
