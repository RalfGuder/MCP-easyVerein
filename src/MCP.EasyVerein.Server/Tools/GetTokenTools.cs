using System.ComponentModel;
using MCP.EasyVerein.Domain.Interfaces;
using ModelContextProtocol.Server;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// MCP tool for logging in to easyVerein with user credentials. The issued token is a secret and is
/// only returned masked; the password is redacted from every message.
/// </summary>
[McpServerToolType]
public sealed class GetTokenTools(IEasyVereinApiClient client)
{
    /// <summary>Number of leading and trailing token characters that stay visible in the masked form.</summary>
    private const int VisibleChars = 4;

    /// <summary>Minimum token length for which leading and trailing characters are shown.</summary>
    private const int MinLengthForPartialMask = 3 * VisibleChars + 1;

    /// <summary>Placeholder that replaces the password in error messages.</summary>
    private const string Redacted = "***";

    /// <summary>Logs in with user credentials and reports whether a token was issued (masked).</summary>
    [McpServerTool(Name = "get_token"), Description(
        "SENSITIVE: Log in to easyVerein with user credentials and check whether an API token is issued. " +
        "The password passes through this conversation — only call this tool when the user explicitly provides " +
        "credentials for this purpose. The token is returned masked only.")]
    public async Task<string> GetToken(
        [Description("Login name, built as '<orgShort>_<email or username>' (e.g. 'abc_some@example.de')")] string username,
        [Description("The user's password")] string password,
        [Description("Two-factor code (only if the account has 2FA enabled)")] string? twoFactorCode,
        CancellationToken ct)
    {
        if (!HasValue(username))
            return "ERROR: The username is required.";
        if (!HasValue(password) || string.IsNullOrWhiteSpace(password))
            return "ERROR: The password is required.";

        try
        {
            var code = HasValue(twoFactorCode) ? twoFactorCode : null;
            var result = await client.GetTokenAsync(username, password, code, ct);

            if (!string.IsNullOrEmpty(result.Token))
                return $"Login successful. Token (masked): {Mask(result.Token)} (length {result.Token.Length}). " +
                       "The full token is not returned for security reasons.";

            if (result.Needs2FA == true)
                return "A two-factor code is required. Call get_token again with twoFactorCode.";

            return "ERROR: The API returned neither a token nor a two-factor challenge.";
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return Redact(ToolError.Format("Could not log in to easyVerein.", ex), password);
        }
    }

    /// <summary>Masks a token, keeping only a few leading and trailing characters of long tokens.</summary>
    private static string Mask(string token) =>
        token.Length >= MinLengthForPartialMask
            ? $"{token[..VisibleChars]}…{token[^VisibleChars..]}"
            : new string('*', token.Length);

    /// <summary>
    /// Removes the password from an error response, also from the inner message (EC-7). The token is
    /// never part of an error, because it only exists in a successful response.
    /// </summary>
    /// <param name="message">The error response.</param>
    /// <param name="secrets">The values to remove; <c>null</c> or empty values are ignored.</param>
    /// <returns>The error response with each secret replaced by <c>***</c>.</returns>
    private static string Redact(string message, params string?[] secrets)
    {
        foreach (var secret in secrets.Where(s => !string.IsNullOrEmpty(s)).OrderByDescending(s => s!.Length))
            message = message.Replace(secret!, Redacted, StringComparison.Ordinal);
        return message;
    }

    /// <summary>
    /// Checks whether a string parameter carries a value (not <c>null</c>, empty or the literal <c>null</c>).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><c>true</c> if the value is set.</returns>
    private static bool HasValue(string? value) =>
        !string.IsNullOrEmpty(value) && !value.Equals("null", StringComparison.OrdinalIgnoreCase);
}
