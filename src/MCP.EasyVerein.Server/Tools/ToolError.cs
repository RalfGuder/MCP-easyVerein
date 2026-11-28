using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// Builds the error responses of all MCP tools in one format (US-0076):
/// <c>ERROR: &lt;operation&gt; API error: HTTP &lt;code&gt;: &lt;Type&gt;: &lt;message&gt;[ Cause: &lt;inner message&gt;]</c>.
/// The operation follows a fixed template per kind (<see cref="List"/>, <see cref="Load"/>,
/// <see cref="Create"/>, <see cref="Update"/>); special tools name their operation in the same form.
/// </summary>
internal static partial class ToolError
{
    /// <summary>The prefix of every error response.</summary>
    internal const string Prefix = "ERROR: ";

    /// <summary>The maximum length of an API message before it is truncated (AK-12).</summary>
    internal const int MaxMessageLength = 500;

    /// <summary>The marker appended to a truncated API message.</summary>
    internal const string TruncatedMarker = "… (truncated)";

    /// <summary>Matches the HTTP status code in messages such as <c>HTTP 401</c>.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\bHTTP ([0-9]{3})\b", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex StatusInMessage();

    /// <summary>Builds the operation text for a list tool, e.g. <c>Could not list bookings.</c></summary>
    /// <param name="resources">The resource in plural, lower case (e.g. <c>bookings</c>).</param>
    /// <returns>The operation text.</returns>
    public static string List(string resources) => $"Could not list {resources}.";

    /// <summary>Builds the operation text for a get tool, e.g. <c>Could not load Booking with ID 5.</c></summary>
    /// <param name="resource">The resource name as used in the tool texts (e.g. <c>Booking</c>).</param>
    /// <param name="id">The ID of the resource.</param>
    /// <returns>The operation text.</returns>
    public static string Load(string resource, long id) => $"Could not load {resource} with ID {id}.";

    /// <summary>Builds the operation text for a create tool, e.g. <c>Could not create booking.</c></summary>
    /// <param name="resource">The resource in lower case (e.g. <c>booking</c>).</param>
    /// <returns>The operation text.</returns>
    public static string Create(string resource) => $"Could not create {resource}.";

    /// <summary>Builds the operation text for an update tool, e.g. <c>Could not update Booking with ID 5.</c></summary>
    /// <param name="resource">The resource name as used in the tool texts (e.g. <c>Booking</c>).</param>
    /// <param name="id">The ID of the resource.</param>
    /// <returns>The operation text.</returns>
    public static string Update(string resource, long id) => $"Could not update {resource} with ID {id}.";

    /// <summary>Builds the not-found response of a get tool (AK-14), e.g. <c>Booking with ID 5 not found.</c></summary>
    /// <param name="resource">The resource name as used in the tool texts (e.g. <c>Booking</c>).</param>
    /// <param name="id">The ID of the resource.</param>
    /// <returns>The response text (without <c>ERROR:</c>).</returns>
    public static string NotFound(string resource, long id) => $"{resource} with ID {id} not found.";

    /// <summary>
    /// Formats the error response of a tool: <c>ERROR: &lt;operation&gt; API error: &lt;description&gt;</c> (AK-8).
    /// </summary>
    /// <param name="operation">The operation that failed, as a sentence ending with a period.</param>
    /// <param name="ex">The exception thrown by the API client.</param>
    /// <returns>The error response.</returns>
    public static string Format(string operation, Exception ex) =>
        $"{Prefix}{operation} API error: {Describe(ex)}";

    /// <summary>
    /// Formats the error response like <see cref="Format(string, Exception)"/>, but passes every part taken
    /// from the exception (message and inner message) through <paramref name="sanitize"/> before it is
    /// truncated, so that a secret reaching across the truncation limit is removed completely (EC-7).
    /// </summary>
    /// <param name="operation">The operation that failed, as a sentence ending with a period.</param>
    /// <param name="ex">The exception thrown by the API client.</param>
    /// <param name="sanitize">Removes secrets from a message part.</param>
    /// <param name="authenticationFailed">
    /// Optional message for a rejected request (401/403) that replaces <see cref="AuthenticationFailed"/>.
    /// </param>
    /// <returns>The error response.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ex"/> or <paramref name="sanitize"/> is <c>null</c>.</exception>
    public static string Format(
        string operation, Exception ex, Func<string, string> sanitize, Func<int?, string>? authenticationFailed = null)
    {
        ArgumentNullException.ThrowIfNull(sanitize);
        return $"{Prefix}{operation} API error: {Describe(ex, sanitize, authenticationFailed)}";
    }

    /// <summary>
    /// Decides whether an exception is reported in the tool response. Cancellation by the caller is not,
    /// it is passed on (AK-15); every other exception is reported, so that no tool surfaces the
    /// generic MCP error (AK-16).
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns><c>true</c> if the exception is reported in the response.</returns>
    public static bool IsReported(Exception ex, CancellationToken ct) =>
        !(ex is OperationCanceledException && ct.IsCancellationRequested);

    /// <summary>
    /// Describes an exception as <c>HTTP &lt;code&gt;: &lt;Type&gt;: &lt;message&gt;[ Cause: &lt;inner&gt;]</c>.
    /// The status prefix is omitted if no status is known or the message already contains it (AK-10);
    /// the inner message is appended only if it adds information (AK-11); long messages are
    /// truncated (AK-12). A rejected API token is described in English (EC-5).
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The description.</returns>
    public static string Describe(Exception ex) => Describe(ex, static m => m, null);

    /// <summary>
    /// Describes an exception like <see cref="Describe(Exception)"/>; message parts are sanitized before
    /// they are truncated, and a rejected request may get its own message.
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <param name="sanitize">Removes secrets from a message part before truncation.</param>
    /// <param name="authenticationFailed">Optional message for 401/403; defaults to <see cref="AuthenticationFailed"/>.</param>
    /// <returns>The description.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ex"/> is <c>null</c>.</exception>
    private static string Describe(Exception ex, Func<string, string> sanitize, Func<int?, string>? authenticationFailed)
    {
        ArgumentNullException.ThrowIfNull(ex);
        var status = GetStatusCode(ex);
        var message = ex is UnauthorizedAccessException
            ? (authenticationFailed ?? AuthenticationFailed)(status)
            : Truncate(sanitize(ex.Message));
        var text = $"{ex.GetType().Name}: {message}";
        if (status is not null && !message.Contains($"HTTP {status}", StringComparison.Ordinal))
            text = $"HTTP {status}: {text}";

        var inner = ex.InnerException?.Message;
        if (!string.IsNullOrWhiteSpace(inner) && !ex.Message.Contains(inner, StringComparison.Ordinal))
            text += $" Cause: {Truncate(sanitize(inner))}";
        return text;
    }

    /// <summary>Builds the English message for a rejected API token.</summary>
    /// <param name="status">The HTTP status code (401 or 403), if known.</param>
    /// <returns>The message, e.g. <c>Authentication failed (HTTP 401). Please check the API token.</c></returns>
    public static string AuthenticationFailed(int? status) =>
        $"Authentication failed{(status is null ? string.Empty : $" (HTTP {status})")}. Please check the API token.";

    /// <summary>Truncates a message after <see cref="MaxMessageLength"/> characters.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The message, truncated and marked with <see cref="TruncatedMarker"/> if it was too long.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <c>null</c>.</exception>
    public static string Truncate(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Length <= MaxMessageLength)
            return message;
        var cut = char.IsHighSurrogate(message[MaxMessageLength - 1]) ? MaxMessageLength - 1 : MaxMessageLength;
        return message[..cut] + TruncatedMarker;
    }

    /// <summary>Gets the HTTP status code from the exception, or from its message if not set.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The status code, or <c>null</c> if none is known.</returns>
    public static int? GetStatusCode(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        if (ex is HttpRequestException { StatusCode: { } code })
            return (int)code;
        try
        {
            var match = StatusInMessage().Match(ex.Message ?? string.Empty);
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
