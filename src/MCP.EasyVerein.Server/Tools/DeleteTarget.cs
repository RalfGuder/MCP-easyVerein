namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// Describes the resource a <see cref="VerifiedDelete"/> call deletes and builds the response texts for it (US-0073, US-0076).
/// </summary>
/// <param name="Resource">The resource description, e.g. <c>Invoice with ID 1</c>.</param>
/// <param name="Plural">
/// <c>true</c> if <paramref name="Resource"/> is grammatically plural (e.g. <c>Contact details with ID 1</c>),
/// so that the texts use <c>have</c>/<c>were</c>/<c>exist</c>.
/// </param>
/// <param name="Success">
/// The tool's own success text (e.g. <c>Lending with ID 1 has been moved to the wastebasket.</c>);
/// <c>null</c> uses <c>&lt;Resource&gt; has been deleted.</c>
/// </param>
internal sealed record DeleteTarget(string Resource, bool Plural = false, string? Success = null)
{
    /// <summary>Gets the message for a successful delete, e.g. <c>Invoice with ID 1 has been deleted.</c></summary>
    public string SuccessMessage => Success ?? $"{Resource} {(Plural ? "have" : "has")} been deleted.";

    /// <summary>Gets the message for a delete of a resource that never existed (AK-6).</summary>
    public string DoesNotExistMessage => $"{Resource} {(Plural ? "do" : "does")} not exist (nothing to delete).";

    /// <summary>Gets the past tense of "to be" matching <see cref="Plural"/> (<c>was</c> or <c>were</c>).</summary>
    public string Was => Plural ? "were" : "was";

    /// <summary>Gets "to exist" in the present tense matching <see cref="Plural"/> (<c>exists</c> or <c>exist</c>).</summary>
    public string Exists => Plural ? "exist" : "exists";
}
