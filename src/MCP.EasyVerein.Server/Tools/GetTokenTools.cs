using System.ComponentModel;
using System.Text.RegularExpressions;
using MCP.EasyVerein.Domain.Interfaces;
using ModelContextProtocol.Server;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// MCP tool for logging in to easyVerein with user credentials. The issued token is a secret and is
/// only returned masked; the password is redacted from every message.
/// </summary>
[McpServerToolType]
public sealed partial class GetTokenTools(IEasyVereinApiClient client)
{
    /// <summary>Number of leading and trailing token characters that stay visible in the masked form.</summary>
    private const int VisibleChars = 4;

    /// <summary>Minimum token length for which leading and trailing characters are shown.</summary>
    private const int MinLengthForPartialMask = 3 * VisibleChars + 1;

    /// <summary>Placeholder that replaces the password in error messages.</summary>
    private const string Redacted = "***";

    /// <summary>Field names whose values are treated as secrets in an error body.</summary>
    private const string SecretFieldNames =
        @"[A-Za-z_\-]*(?:token|key|secret|password|passwort|jwt)|access|refresh|session|credentials?";

    /// <summary>
    /// Matches a JSON field with a secret name, e.g. <c>"token":"abc"</c>; the value may be cut off by truncation.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(""(?:" + SecretFieldNames + @")""\s*:\s*)""(?:[^""\\…]|\\.)*""?",
        RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 100)]
    private static partial Regex SecretJsonField();

    /// <summary>Matches a form or query field with a secret name, e.g. <c>token=abc</c>.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\b((?:" + SecretFieldNames + @")=)[^&\s""',;…]+",
        RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 100)]
    private static partial Regex SecretFormField();

    /// <summary>Matches an authorization value, e.g. <c>Bearer abc</c> or <c>Authorization: Token abc</c>.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\b(Bearer\s+|Authorization:\s*(?:Token|Bearer|Basic)?\s*)[^\s""',;…]+",
        RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 100)]
    private static partial Regex SecretAuthorization();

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
            // Redact first, then truncate (EC-7): a secret at the truncation limit must not survive partly.
            var secrets = new[] { password, HasValue(twoFactorCode) ? twoFactorCode : null };
            return ToolError.Format(
                "Could not log in to easyVerein.", ex, m => Redact(m, secrets), LoginFailed);
        }
    }

    /// <summary>
    /// Builds the message for a rejected login (401/403): with <c>get_token</c> the username or the password
    /// is wrong, there is no API token yet.
    /// </summary>
    /// <param name="status">The HTTP status code, if known.</param>
    /// <returns>The message, e.g. <c>Authentication failed (HTTP 401). Please check username and password.</c></returns>
    private static string LoginFailed(int? status) =>
        $"Authentication failed{(status is null ? string.Empty : $" (HTTP {status})")}. Please check username and password.";

    /// <summary>Masks a token, keeping only a few leading and trailing characters of long tokens.</summary>
    private static string Mask(string token) =>
        token.Length >= MinLengthForPartialMask
            ? $"{token[..VisibleChars]}…{token[^VisibleChars..]}"
            : new string('*', token.Length);

    /// <summary>
    /// Removes the password and every token-like value from one part of an error response (message or
    /// inner message) before it is truncated (EC-7): the API may echo secrets in its error body,
    /// e.g. <c>{"token":"…"}</c>.
    /// </summary>
    /// <param name="message">The message part.</param>
    /// <param name="secrets">The values to remove; <c>null</c> or empty values are ignored.</param>
    /// <returns>The message part with each secret replaced by <c>***</c>.</returns>
    private static string Redact(string message, params string?[] secrets)
    {
        foreach (var secret in secrets.Where(s => !string.IsNullOrEmpty(s)).OrderByDescending(s => s!.Length))
            message = message.Replace(secret!, Redacted, StringComparison.Ordinal);
        try
        {
            message = SecretJsonField().Replace(message, $"$1\"{Redacted}\"");
            message = SecretFormField().Replace(message, $"$1{Redacted}");
            return SecretAuthorization().Replace(message, $"$1{Redacted}");
        }
        catch (RegexMatchTimeoutException)
        {
            return "(details hidden because they may contain secrets)";
        }
    }

    /// <summary>
    /// Checks whether a string parameter carries a value (not <c>null</c>, empty or the literal <c>null</c>).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><c>true</c> if the value is set.</returns>
    private static bool HasValue(string? value) =>
        !string.IsNullOrEmpty(value) && !value.Equals("null", StringComparison.OrdinalIgnoreCase);
}
