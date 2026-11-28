namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// Deletes a resource and, if the API reports an error, re-reads it so that the tool response
/// matches the actual state (US-0073, US-0076): gone or in the wastebasket → success with a note,
/// 404 and not found → "does not exist", still there → <c>ERROR:</c>, re-read fails as well →
/// <c>ERROR:</c> stating that it is unclear whether it was deleted. A rejected API token means
/// nothing was deleted, so no re-read happens. Cancellation by the caller is passed on.
/// </summary>
internal static class VerifiedDelete
{
    /// <summary>The prefix of every error response; shared with <see cref="ToolError"/>.</summary>
    internal const string ErrorPrefix = ToolError.Prefix;

    /// <summary>
    /// Maps a re-read resource to its state: <c>null</c> is not found, a resource with a deletion
    /// marker is in the wastebasket (AK-7), anything else still exists.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="entity">The re-read resource, or <c>null</c> if not found.</param>
    /// <param name="deletedBy">Optional accessor of the deletion marker (e.g. <c>_deletedBy</c>).</param>
    /// <returns>The state of the resource.</returns>
    public static DeleteState StateOf<T>(T? entity, Func<T, string?>? deletedBy = null) where T : class
    {
        if (entity is null)
            return DeleteState.NotFound;
        if (deletedBy is not null && !string.IsNullOrEmpty(deletedBy(entity)))
            return DeleteState.InWastebasket;
        return DeleteState.Exists;
    }

    /// <summary>
    /// Runs the delete and returns a response that reflects the actual state of the resource.
    /// </summary>
    /// <param name="target">The resource being deleted; provides the response texts.</param>
    /// <param name="delete">Deletes the resource.</param>
    /// <param name="read">Re-reads the resource and returns its state (see <see cref="StateOf{T}"/>).</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns>The success message (optionally with a note), the "does not exist" message or an <c>ERROR:</c> message.</returns>
    /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    public static async Task<string> RunAsync(
        DeleteTarget target,
        Func<Task> delete,
        Func<Task<DeleteState>> read,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(read);

        var deleteError = await TryDeleteAsync(delete, ct);
        if (deleteError is null)
            return target.SuccessMessage;

        if (deleteError is UnauthorizedAccessException)
            return $"{ErrorPrefix}{target.Resource} {target.Was} not deleted. " +
                   ToolError.AuthenticationFailed(ToolError.GetStatusCode(deleteError));

        var apiError = ToolError.Describe(deleteError);
        var (state, readError) = await TryReadAsync(read, ct);
        if (readError is not null)
            return $"{ErrorPrefix}It is unclear whether {target.Resource} {target.Was} deleted. " +
                   $"The API reported an error while deleting ({apiError}), " +
                   $"and re-reading failed as well ({ToolError.Describe(readError)}).";

        return state switch
        {
            DeleteState.Exists =>
                $"{ErrorPrefix}{target.Resource} {target.Was} not deleted and still {target.Exists}. API error: {apiError}",
            DeleteState.NotFound when ToolError.GetStatusCode(deleteError) == 404 => target.DoesNotExistMessage,
            _ => $"{target.SuccessMessage} Note: the API reported an error while deleting ({apiError}), " +
                 "but re-reading shows it no longer exists."
        };
    }

    /// <summary>Runs the delete.</summary>
    /// <param name="delete">Deletes the resource.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns><c>null</c> on success, otherwise the failure.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    private static async Task<Exception?> TryDeleteAsync(Func<Task> delete, CancellationToken ct)
    {
        try
        {
            await delete();
            return null;
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ex;
        }
    }

    /// <summary>Re-reads the resource.</summary>
    /// <param name="read">Re-reads the resource and returns its state.</param>
    /// <param name="ct">Cancellation token of the tool call.</param>
    /// <returns>The state of the resource, or the failure of the re-read.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    private static async Task<(DeleteState State, Exception? Error)> TryReadAsync(
        Func<Task<DeleteState>> read, CancellationToken ct)
    {
        try
        {
            return (await read(), null);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return (DeleteState.Exists, ex);
        }
    }
}
