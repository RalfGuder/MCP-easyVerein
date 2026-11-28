using System.Net;
using MCP.EasyVerein.Server.Tools;

namespace MCP.EasyVerein.Server.Tests;

/// <summary>Tests for US-0076: the common error format built by <see cref="ToolError"/>.</summary>
public class ToolErrorTests
{
    /// <summary>AK-8: the response names operation, status code, exception type and message.</summary>
    [Fact]
    public void Format_WithStatusOnException_BuildsFullFormat()
    {
        var ex = new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway);

        Assert.Equal("ERROR: Could not list bookings. API error: HTTP 502: HttpRequestException: bad gateway",
            ToolError.Format(ToolError.List("bookings"), ex));
    }

    /// <summary>AK-9: the operation templates per kind.</summary>
    [Fact]
    public void Operations_FollowTheTemplates()
    {
        Assert.Equal("Could not list bookings.", ToolError.List("bookings"));
        Assert.Equal("Could not load Booking with ID 5.", ToolError.Load("Booking", 5));
        Assert.Equal("Could not create booking.", ToolError.Create("booking"));
        Assert.Equal("Could not update Booking with ID 5.", ToolError.Update("Booking", 5));
    }

    /// <summary>AK-14: the not-found text of get tools.</summary>
    [Fact]
    public void NotFound_UsesTheCommonSentence()
    {
        Assert.Equal("Booking with ID 5 not found.", ToolError.NotFound("Booking", 5));
    }

    /// <summary>AK-10: the status prefix is omitted if the message already names it.</summary>
    [Fact]
    public void Describe_WhenMessageContainsStatus_OmitsPrefix()
    {
        var ex = new HttpRequestException("HTTP 500 (Internal Server Error): boom", null, HttpStatusCode.InternalServerError);

        Assert.Equal("HttpRequestException: HTTP 500 (Internal Server Error): boom", ToolError.Describe(ex));
    }

    /// <summary>AK-10: without a known status (e.g. network error) the prefix is omitted.</summary>
    [Fact]
    public void Describe_WithoutStatus_OmitsPrefix()
    {
        Assert.Equal("HttpRequestException: No such host is known.",
            ToolError.Describe(new HttpRequestException("No such host is known.")));
    }

    /// <summary>AK-11: a new inner message is appended as Cause; no "Inner:" anymore.</summary>
    [Fact]
    public void Describe_WithNewInnerMessage_AppendsCause()
    {
        var ex = new HttpRequestException("Connection failed", new IOException("Connection reset by peer"));

        var text = ToolError.Describe(ex);

        Assert.Equal("HttpRequestException: Connection failed Cause: Connection reset by peer", text);
        Assert.DoesNotContain("Inner:", text);
    }

    /// <summary>AK-11: an inner message that is empty or already contained is not appended.</summary>
    [Fact]
    public void Describe_WithEmptyOrRepeatedInnerMessage_OmitsCause()
    {
        Assert.Equal("InvalidOperationException: timeout after 30s",
            ToolError.Describe(new InvalidOperationException("timeout after 30s", new TimeoutException("timeout after 30s"))));
        Assert.Equal("InvalidOperationException: x",
            ToolError.Describe(new InvalidOperationException("x", new CustomMessageException(""))));
    }

    /// <summary>AK-12: an API message over 500 characters is truncated and marked.</summary>
    [Fact]
    public void Describe_WithLongMessage_Truncates()
    {
        var html = "<html>" + new string('x', 1000) + "</html>";
        var ex = new HttpRequestException(html, null, HttpStatusCode.BadGateway);

        var text = ToolError.Describe(ex);

        Assert.Equal("HTTP 502: HttpRequestException: " + html[..500] + "… (truncated)", text);
    }

    /// <summary>AK-12: a message of exactly 500 characters is kept.</summary>
    [Fact]
    public void Describe_WithMessageOf500Chars_KeepsIt()
    {
        var message = new string('y', 500);

        Assert.Equal("InvalidOperationException: " + message, ToolError.Describe(new InvalidOperationException(message)));
    }

    /// <summary>EC-6: an empty API message does not crash and keeps the format.</summary>
    [Fact]
    public void Format_WithEmptyMessage_KeepsFormat()
    {
        var ex = new HttpRequestException("", null, HttpStatusCode.InternalServerError);

        Assert.Equal("ERROR: Could not load Booking with ID 5. API error: HTTP 500: HttpRequestException: ",
            ToolError.Format(ToolError.Load("Booking", 5), ex));
    }

    /// <summary>EC-5: a rejected token is described in English with the status code.</summary>
    /// <param name="status">The HTTP status code.</param>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public void Describe_WithAuthenticationFailure_IsEnglish(int status)
    {
        var ex = new UnauthorizedAccessException(
            $"Authentifizierung fehlgeschlagen (HTTP {status}). Bitte prüfen Sie Ihren API-Token.");

        Assert.Equal(
            $"ERROR: Could not update Booking with ID 5. API error: UnauthorizedAccessException: Authentication failed (HTTP {status}). Please check the API token.",
            ToolError.Format(ToolError.Update("Booking", 5), ex));
    }

    /// <summary>AK-15: cancellation by the caller is not reported; other cancellations (timeouts) are.</summary>
    [Fact]
    public void IsReported_PassesOnCallerCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.False(ToolError.IsReported(new OperationCanceledException(), cts.Token));
        Assert.True(ToolError.IsReported(new TaskCanceledException("timeout"), CancellationToken.None));
        Assert.True(ToolError.IsReported(new InvalidOperationException(), cts.Token));
    }

    /// <summary>The status code is taken from the exception or from <c>HTTP nnn</c> in the message.</summary>
    [Fact]
    public void GetStatusCode_ReadsPropertyOrMessage()
    {
        Assert.Equal(404, ToolError.GetStatusCode(new HttpRequestException("x", null, HttpStatusCode.NotFound)));
        Assert.Equal(401, ToolError.GetStatusCode(new UnauthorizedAccessException("fehlgeschlagen (HTTP 401).")));
        Assert.Null(ToolError.GetStatusCode(new InvalidOperationException("no code")));
    }

    /// <summary>Verifies that truncation never splits a surrogate pair at the limit.</summary>
    [Fact]
    public void Truncate_WithSurrogatePairAtLimit_DoesNotSplitIt()
    {
        var message = new string('a', ToolError.MaxMessageLength - 1) + "😀" + "rest";

        var result = ToolError.Truncate(message);

        Assert.Equal(new string('a', ToolError.MaxMessageLength - 1) + ToolError.TruncatedMarker, result);
    }

    /// <summary>Verifies that <see cref="ToolError.Truncate"/> rejects <c>null</c>.</summary>
    [Fact]
    public void Truncate_WithNull_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ToolError.Truncate(null!));
    }

    /// <summary>Verifies that the sanitizer runs before truncation, for message and inner message.</summary>
    [Fact]
    public void Format_WithSanitizer_SanitizesBeforeTruncation()
    {
        var secret = new string('s', 40);
        var ex = new HttpRequestException(new string('x', 490) + secret,
            new InvalidOperationException(new string('y', 495) + secret));

        var result = ToolError.Format("Could not do it.", ex, m => m.Replace(secret, "***"));

        Assert.DoesNotContain("sss", result);
        Assert.Contains("xxx***", result);
        Assert.Contains(" Cause: yyy", result);
    }

    /// <summary>An exception whose message can be set to an empty string.</summary>
    /// <param name="message">The message.</param>
    private sealed class CustomMessageException(string message) : Exception(message);
}
