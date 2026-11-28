using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// Deletes a resource and, if the API reports an error, re-reads it so that the tool response
/// matches the actual state (US-0073): gone → success with a note, still there → <c>ERROR:</c>,
/// re-read fails as well → <c>ERROR:</c> stating that it is unclear whether it was deleted.
/// A rejected API token means nothing was deleted, so no re-read happens. Cancellation by the
/// caller and programming errors are passed on.
/// </summary>
internal static partial class VerifiedDelete
{
    /// <summary>
    /// The prefix of every error response of a verified delete; also used by the invoice tools,
    /// so that <c>delete_invoice</c> reports errors like all other invoice tools.
    /// </summary>
    internal const string ErrorPrefix = "ERROR: ";

    /// <summary>Matches the HTTP status code in messages such as <c>HTTP 401</c>.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\bHTTP ([0-9]{3})\b", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex StatusInMessage();

    /// <summary>
    /// Runs the delete and returns a response that reflects the actual state of the resource.
    /// </summary>
    /// <param name="target">The resource being deleted; provides the response texts.</param>
    /// <param name="delete">Deletes the resource.</param>
    /// <param name="exists">Re-reads the resource; returns <c>true</c> if it still exists, <c>false</c> if not found.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns>The success message (optionally with a note) or an <c>ERROR:</c> message.</returns>
    /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    public static async Task<string> RunAsync(
        DeleteTarget target,
        Func<Task> delete,
        Func<Task<bool>> exists,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(exists);

        var deleteError = await TryDeleteAsync(delete, ct);
        if (deleteError is null)
            return target.SuccessMessage;

        if (deleteError is UnauthorizedAccessException)
            return AuthenticationError(target, deleteError);

        var apiError = DescribeError(deleteError);
        var (stillExists, readError) = await TryReadExistsAsync(exists, ct);
        if (readError is not null)
            return $"{ErrorPrefix}It is unclear whether {target.Resource} {target.Was} deleted. " +
                   $"The API reported an error while deleting ({apiError}), " +
                   $"and re-reading failed as well ({DescribeError(readError)}).";

        return stillExists
            ? $"{ErrorPrefix}{target.Resource} {target.Was} not deleted and still {target.Exists}. API error: {apiError}"
            : $"{target.SuccessMessage} Note: the API reported an error while deleting ({apiError}), " +
              "but re-reading shows it no longer exists.";
    }

    /// <summary>Runs the delete.</summary>
    /// <param name="delete">Deletes the resource.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns><c>null</c> on success, otherwise the API failure.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    private static async Task<Exception?> TryDeleteAsync(Func<Task> delete, CancellationToken ct)
    {
        try
        {
            await delete();
            return null;
        }
        catch (Exception ex) when (IsApiFailure(ex, ct))
        {
            return ex;
        }
    }

    /// <summary>Re-reads the resource.</summary>
    /// <param name="exists">Re-reads the resource; returns <c>true</c> if it still exists.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns>Whether the resource still exists, or the API failure of the re-read.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    private static async Task<(bool Exists, Exception? Error)> TryReadExistsAsync(
        Func<Task<bool>> exists, CancellationToken ct)
    {
        try
        {
            return (await exists(), null);
        }
        catch (Exception ex) when (IsApiFailure(ex, ct))
        {
            return (false, ex);
        }
    }

    /// <summary>
    /// Decides whether an exception is a failure of the API call that the response should report.
    /// Cancellation by the caller and programming errors are not, they are passed on.
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns><c>true</c> if the exception is reported in the response.</returns>
    private static bool IsApiFailure(Exception ex, CancellationToken ct) =>
        !(ex is OperationCanceledException && ct.IsCancellationRequested)
        && ex is not (NullReferenceException or ArgumentException or InvalidCastException
            or IndexOutOfRangeException or NotImplementedException);

    /// <summary>Builds the response for a rejected API token: nothing was deleted.</summary>
    /// <param name="target">The resource being deleted.</param>
    /// <param name="ex">The authentication failure.</param>
    /// <returns>The <c>ERROR:</c> message.</returns>
    private static string AuthenticationError(DeleteTarget target, Exception ex)
    {
        var status = GetStatusCode(ex);
        var code = status is null ? string.Empty : $" (HTTP {status})";
        return $"{ErrorPrefix}{target.Resource} {target.Was} not deleted. Authentication failed{code}. " +
               "Please check the API token.";
    }

    /// <summary>
    /// Formats an exception as <c>HTTP &lt;code&gt;: &lt;Type&gt;: &lt;message&gt;</c>. The status prefix is
    /// omitted if no status is known or the message already contains it.
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The description.</returns>
    private static string DescribeError(Exception ex)
    {
        var status = GetStatusCode(ex);
        var text = $"{ex.GetType().Name}: {ex.Message}";
        return status is null || ex.Message.Contains($"HTTP {status}", StringComparison.Ordinal)
            ? text
            : $"HTTP {status}: {text}";
    }

    /// <summary>Gets the HTTP status code from the exception, or from its message if not set.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The status code, or <c>null</c> if none is known.</returns>
    private static int? GetStatusCode(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: { } code })
            return (int)code;
        try
        {
            var match = StatusInMessage().Match(ex.Message);
            return match.Success && int.TryParse(
                match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}
