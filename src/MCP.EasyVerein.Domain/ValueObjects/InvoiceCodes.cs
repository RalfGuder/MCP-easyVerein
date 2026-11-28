namespace MCP.EasyVerein.Domain.ValueObjects;

/// <summary>
/// Allowed API codes for the invoice fields <c>kind</c> and <c>paymentInformation</c> (US-0072).
/// The easyVerein API only accepts these exact spellings; callers may use any casing.
/// </summary>
public static class InvoiceCodes
{
    /// <summary>Allowed values of the invoice field <c>kind</c> in API spelling.</summary>
    public static readonly IReadOnlyList<string> Kinds = new[]
    {
        "balance", "donation", "membership", "revenue", "expense", "cancel", "credit", "selfIssuedReceipt"
    };

    /// <summary>Allowed values of the invoice field <c>paymentInformation</c> in API spelling.</summary>
    public static readonly IReadOnlyList<string> PaymentInformation = new[]
    {
        "nothing", "account", "debit", "cash"
    };

    /// <summary>
    /// Maps a caller value to its API code, ignoring casing and surrounding whitespace.
    /// </summary>
    /// <param name="value">The caller value.</param>
    /// <param name="allowed">The allowed API codes.</param>
    /// <returns>The matching API code, or <c>null</c> if the value is not allowed.</returns>
    public static string? Normalize(string value, IReadOnlyList<string> allowed)
    {
        var trimmed = value.Trim();
        return allowed.FirstOrDefault(code => code.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
