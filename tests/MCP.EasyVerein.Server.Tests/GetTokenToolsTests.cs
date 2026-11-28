using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Server.Tools;
using Moq;

namespace MCP.EasyVerein.Server.Tests;

/// <summary>Unit tests for the <see cref="GetTokenTools"/> MCP tool wrapper.</summary>
public class GetTokenToolsTests
{
    /// <summary>
    /// Verifies that a successful login returns only a masked token, never the full token.
    /// </summary>
    [Fact]
    public async Task GetToken_OnSuccess_ReturnsMaskedTokenOnly()
    {
        const string token = "abcd1234567890wxyz";
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync("kv_user@example.org", "s3cret", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetTokenResult { Token = token });

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("kv_user@example.org", "s3cret", null, CancellationToken.None);

        Assert.DoesNotContain(token, result);
        Assert.Contains("abcd…wxyz", result);
        Assert.Contains("18", result);
    }

    /// <summary>
    /// Verifies that a short token is masked completely.
    /// </summary>
    [Fact]
    public async Task GetToken_WithShortToken_MasksCompletely()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetTokenResult { Token = "short123" });

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("kv_user", "pw", null, CancellationToken.None);

        Assert.DoesNotContain("short", result);
        Assert.DoesNotContain("123", result);
    }

    /// <summary>
    /// Verifies that a two-factor challenge is reported and the provided code is forwarded.
    /// </summary>
    [Fact]
    public async Task GetToken_WithTwoFactorChallenge_ReportsThatCodeIsRequired()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync("kv_user", "pw", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetTokenResult { Needs2FA = true });

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("kv_user", "pw", "null", CancellationToken.None);

        Assert.Contains("two-factor", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ERROR", result);
    }

    /// <summary>
    /// Verifies that missing credentials are rejected before calling the API.
    /// </summary>
    [Theory]
    [InlineData("", "pw")]
    [InlineData("null", "pw")]
    [InlineData("kv_user", "")]
    [InlineData("kv_user", "   ")]
    public async Task GetToken_WithMissingCredentials_ReturnsErrorWithoutCallingClient(string username, string password)
    {
        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken(username, password, null, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
    }

    /// <summary>
    /// Verifies that the password is redacted from error messages, even if an exception echoes it.
    /// </summary>
    [Fact]
    public async Task GetToken_OnException_RedactsPassword()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("HTTP 400: invalid password 'Geheim!42'",
                new InvalidOperationException("inner Geheim!42")));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("kv_user", "Geheim!42", null, CancellationToken.None);

        Assert.StartsWith("ERROR: Could not log in to easyVerein. API error: HttpRequestException: HTTP 400: invalid password", result);
        Assert.Contains(" Cause: inner ***", result);
        Assert.DoesNotContain("Geheim!42", result);
    }

    /// <summary>
    /// Verifies that token-like fields in an error body are redacted (EC-7), together with the password.
    /// </summary>
    [Theory]
    [InlineData("{\"password\":\"Geheim-123!\",\"token\":\"abc123secret\"}")]
    [InlineData("{\"key\": \"abc123secret\", \"detail\": \"bad\"}")]
    [InlineData("{\"access\":\"abc123secret\",\"refresh\":\"abc123secret\"}")]
    [InlineData("{\"api_key\":\"abc123secret\"}")]
    [InlineData("{\"Token\" : \"abc123secret\"}")]
    [InlineData("token=abc123secret&x=1")]
    [InlineData("Authorization: Bearer abc123secret")]
    [InlineData("Authorization: Token abc123secret")]
    public async Task GetToken_OnException_RedactsTokenFieldsFromErrorBody(string body)
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException($"HTTP 400 (Bad Request): {body}",
                new InvalidOperationException($"inner {body}")));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", "Geheim-123!", null, CancellationToken.None);

        Assert.StartsWith("ERROR: Could not log in to easyVerein. API error: HttpRequestException: HTTP 400 (Bad Request): ", result);
        Assert.DoesNotContain("abc123secret", result);
        Assert.DoesNotContain("Geheim-123!", result);
    }

    /// <summary>
    /// Verifies that a token cut off by the truncation of a long error body is redacted as well.
    /// </summary>
    [Fact]
    public async Task GetToken_OnException_RedactsTokenCutByTruncation()
    {
        var body = new string('x', 462) + "{\"token\":\"abc123secretabc123secretabc123secret\"}";
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException($"HTTP 400 (Bad Request): {body}"));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", "pw-xyz", null, CancellationToken.None);

        Assert.DoesNotContain("abc1", result);
    }

    /// <summary>
    /// Verifies that an echoed password reaching across the truncation limit is removed completely:
    /// redaction runs before truncation, also for the inner message (EC-7).
    /// </summary>
    [Fact]
    public async Task GetToken_OnException_RedactsPasswordBeforeTruncation()
    {
        var password = "Pw" + new string('q', 60) + "Ende!";
        var body = new string('x', 470) + password;
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException($"HTTP 400 (Bad Request): {body}",
                new InvalidOperationException("inner " + new string('y', 480) + password)));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", password, null, CancellationToken.None);

        Assert.StartsWith("ERROR: Could not log in to easyVerein. API error: HttpRequestException: HTTP 400 (Bad Request): ", result);
        Assert.DoesNotContain("Pwqq", result);
        Assert.DoesNotContain("qqqq", result);
        Assert.Contains(" Cause: inner ", result);
    }

    /// <summary>Verifies that an echoed two-factor code is redacted from the error response.</summary>
    [Fact]
    public async Task GetToken_OnException_RedactsTwoFactorCode()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("HTTP 400 (Bad Request): invalid code 918273"));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", "pw-xyz", "918273", CancellationToken.None);

        Assert.DoesNotContain("918273", result);
        Assert.Contains("invalid code ***", result);
    }

    /// <summary>
    /// Verifies that a rejected login (401/403) points to username and password, not to an API token.
    /// </summary>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task GetToken_OnAuthenticationFailure_AsksToCheckUsernameAndPassword(int status)
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException($"Authentifizierung fehlgeschlagen (HTTP {status})."));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", "pw-xyz", null, CancellationToken.None);

        Assert.Equal(
            "ERROR: Could not log in to easyVerein. API error: UnauthorizedAccessException: " +
            $"Authentication failed (HTTP {status}). Please check username and password.",
            result);
        Assert.DoesNotContain("API token", result);
    }

    /// <summary>
    /// Verifies that non-secret fields of an error body stay readable after redaction.
    /// </summary>
    [Fact]
    public async Task GetToken_OnException_KeepsNonSecretFields()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("HTTP 400 (Bad Request): {\"detail\":\"Invalid credentials\",\"token\":\"abc123secret\"}"));

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("abnahme", "pw-xyz", null, CancellationToken.None);

        Assert.Contains("\"detail\":\"Invalid credentials\"", result);
        Assert.Contains("\"token\":\"***\"", result);
    }

    /// <summary>
    /// Verifies that an empty API answer (neither token nor challenge) is reported as an error.
    /// </summary>
    [Fact]
    public async Task GetToken_WithoutTokenAndChallenge_ReturnsError()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.GetTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetTokenResult());

        var tools = new GetTokenTools(mock.Object);

        var result = await tools.GetToken("kv_user", "pw", null, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
    }
}
