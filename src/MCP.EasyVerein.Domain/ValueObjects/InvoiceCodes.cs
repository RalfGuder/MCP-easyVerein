using System.Collections.Frozen;
using System.Diagnostics;

namespace MCP.EasyVerein.Domain.ValueObjects;

/// <summary>
/// Allowed API codes for the invoice fields <c>kind</c> and <c>paymentInformation</c> (US-0072).
/// The easyVerein API only accepts these exact spellings; callers may use any casing.
/// </summary>
public static class InvoiceCodes
{
    /// <summary>Allowed values of the invoice field <c>kind</c> in API spelling (read-only).</summary>
    public static readonly IReadOnlyList<string> Kinds = Array.AsReadOnly(new[]
    {
        "balance", "donation", "membership", "revenue", "expense", "cancel", "credit", "selfIssuedReceipt"
    });

    /// <summary>Allowed values of the invoice field <c>paymentInformation</c> in API spelling (read-only).</summary>
    public static readonly IReadOnlyList<string> PaymentInformation = Array.AsReadOnly(new[]
    {
        "nothing", "account", "debit", "cash"
    });

    /// <summary>Maps every kind (any casing) to its API spelling.</summary>
    private static readonly FrozenDictionary<string, string> KindLookup = ToLookup(Kinds);

    /// <summary>Maps every payment information value (any casing) to its API spelling.</summary>
    private static readonly FrozenDictionary<string, string> PaymentInformationLookup = ToLookup(PaymentInformation);

    /// <summary>Maps a caller value to its <c>kind</c> API code, ignoring casing and surrounding whitespace.</summary>
    /// <param name="value">The caller value.</param>
    /// <returns>The matching API code, or <c>null</c> if the value is not an allowed kind.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    public static string? NormalizeKind(string value) => Lookup(value, KindLookup);

    /// <summary>Maps a caller value to its <c>paymentInformation</c> API code, ignoring casing and surrounding whitespace.</summary>
    /// <param name="value">The caller value.</param>
    /// <returns>The matching API code, or <c>null</c> if the value is not an allowed payment information.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    public static string? NormalizePaymentInformation(string value) => Lookup(value, PaymentInformationLookup);

    /// <summary>Looks up the trimmed value in a case-insensitive code table.</summary>
    /// <param name="value">The caller value.</param>
    /// <param name="lookup">The code table.</param>
    /// <returns>The API code, or <c>null</c> if the value is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    private static string? Lookup(string value, FrozenDictionary<string, string> lookup)
    {
        ArgumentNullException.ThrowIfNull(value);
        Debug.Assert(lookup.Count > 0, "lookup must contain at least one code");
        return lookup.TryGetValue(value.Trim(), out var code) ? code : null;
    }

    /// <summary>Builds a case-insensitive table that maps each code to itself.</summary>
    /// <param name="codes">The API codes.</param>
    /// <returns>The code table.</returns>
    private static FrozenDictionary<string, string> ToLookup(IReadOnlyList<string> codes)
    {
        Debug.Assert(codes.Count > 0, "codes must contain at least one code");
        return codes.ToFrozenDictionary(code => code, code => code, StringComparer.OrdinalIgnoreCase);
    }
}
