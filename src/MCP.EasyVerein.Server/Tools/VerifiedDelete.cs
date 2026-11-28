using System.Net.Http;
using System.Text.RegularExpressions;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// Deletes a resource and, if the API reports an error, re-reads it so that the tool response
/// matches the actual state (US-0073): gone → success with a note, still there → <c>ERROR:</c>,
/// re-read fails as well → <c>ERROR:</c> stating that it is unclear whether it was deleted.
/// Cancellation by the caller is passed on without re-reading.
/// </summary>
public static class VerifiedDelete
{
    /// <summary>Matches the HTTP status code in messages such as <c>HTTP 401</c>.</summary>
    private static readonly Regex StatusInMessage = new(@"\bHTTP (\d{3})\b", RegexOptions.Compiled);

    /// <summary>
    /// Runs the delete and returns a response that reflects the actual state of the resource.
    /// </summary>
    /// <param name="delete">Deletes the resource.</param>
    /// <param name="exists">Re-reads the resource; returns <c>true</c> if it still exists, <c>false</c> if not found.</param>
    /// <param name="successMessage">The message for a successful delete, e.g. <c>Invoice with ID 1 has been deleted.</c></param>
    /// <param name="resource">The resource description used in error messages, e.g. <c>Invoice with ID 1</c>.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns>The success message (optionally with a note) or an <c>ERROR:</c> message.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    public static async Task<string> RunAsync(
        Func<Task> delete,
        Func<Task<bool>> exists,
        string successMessage,
        string resource,
        CancellationToken ct)
    {
        Exception deleteError;
        try
        {
            await delete();
            return successMessage;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            deleteError = ex;
        }

        var apiError = Describe(deleteError);
        bool stillExists;
        try
        {
            stillExists = await exists();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception readError)
        {
            return $"ERROR: It is unclear whether {resource} was deleted. " +
                   $"The API reported an error while deleting ({apiError}), " +
                   $"and re-reading failed as well ({Describe(readError)}).";
        }

        return stillExists
            ? $"ERROR: {resource} was not deleted and still exists. API error: {apiError}"
            : $"{successMessage} Note: the API reported an error while deleting ({apiError}), " +
              "but re-reading shows it no longer exists.";
    }

    /// <summary>Formats an exception as <c>HTTP &lt;code&gt;: &lt;Type&gt;: &lt;message&gt;</c>, without status if unknown.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The description.</returns>
    private static string Describe(Exception ex)
    {
        var status = StatusCode(ex);
        var text = $"{ex.GetType().Name}: {ex.Message}";
        return status is null ? text : $"HTTP {status}, {text}";
    }

    /// <summary>Gets the HTTP status code from the exception, or from its message if not set.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The status code, or <c>null</c> if none is known.</returns>
    private static int? StatusCode(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: { } code })
            return (int)code;
        var match = StatusInMessage.Match(ex.Message);
        return match.Success ? int.Parse(match.Groups[1].Value) : null;
    }
}
