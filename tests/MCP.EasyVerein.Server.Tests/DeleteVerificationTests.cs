using System.Net;
using System.Reflection;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Server.Tools;
using ModelContextProtocol.Server;
using Moq;

namespace MCP.EasyVerein.Server.Tests;

/// <summary>
/// Tests for US-0073/US-0076: every <c>delete_*</c> tool reports the actual state
/// after a failed delete, and no <c>delete_*</c> tool surfaces the generic MCP error.
/// The decision logic is tested once against <see cref="VerifiedDelete"/>; the tool tests only check the wiring.
/// </summary>
public class DeleteVerificationTests
{
    /// <summary>
    /// The number of <c>delete_*</c> tools the server had when US-0073 was built. The reflection lookup
    /// must find at least these, otherwise it silently tests fewer tools.
    /// </summary>
    private const int MinimumDeleteToolCount = 22;

    /// <summary>The target used by the <see cref="VerifiedDelete"/> tests.</summary>
    private static readonly DeleteTarget Invoice42 = new("Invoice with ID 42");

    /// <summary>Creates a configuration with API URL <c>https://easyverein.com/api</c> and version <c>v2.0</c>.</summary>
    private static EasyVereinConfiguration CreateConfig() => new()
    {
        ApiKey = "test",
        ApiUrl = "https://easyverein.com/api",
        ApiVersion = "v2.0"
    };

    /// <summary>Creates an exception like the one the API client throws for an error status.</summary>
    /// <param name="status">The HTTP status code.</param>
    /// <param name="body">The response body.</param>
    /// <returns>The exception.</returns>
    private static HttpRequestException ApiError(HttpStatusCode status, string body) =>
        new($"HTTP {(int)status} ({status}): {body}", null, status);

    /// <summary>Creates an exception like the one the API client throws for a rejected token.</summary>
    /// <param name="status">The HTTP status code (401 or 403).</param>
    /// <returns>The exception.</returns>
    private static UnauthorizedAccessException AuthError(int status) =>
        new($"Authentifizierung fehlgeschlagen (HTTP {status}). Bitte prüfen Sie Ihren API-Token.");

    /// <summary>Returns a re-read that must not be called.</summary>
    /// <returns>A delegate that fails the test when invoked.</returns>
    private static Func<Task<DeleteState>> NoReRead() =>
        () => throw new Xunit.Sdk.XunitException("The resource must not be re-read.");

    // ---------- VerifiedDelete ----------

    /// <summary>AK-1/AK-2: a successful delete reports success without re-reading.</summary>
    [Fact]
    public async Task Run_WhenDeleteSucceeds_ReportsSuccess()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42, () => Task.CompletedTask, NoReRead(), CancellationToken.None);

        Assert.Equal("Invoice with ID 42 has been deleted.", result);
    }

    /// <summary>AK-3: delete fails, re-read says not found → success with a note naming status and message once.</summary>
    [Fact]
    public async Task Run_WhenDeleteFailsAndGone_ReportsSuccessWithNote()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw ApiError(HttpStatusCode.InternalServerError, "boom"),
            () => Task.FromResult(DeleteState.NotFound), CancellationToken.None);

        Assert.Equal(
            "Invoice with ID 42 has been deleted. Note: the API reported an error while deleting " +
            "(HttpRequestException: HTTP 500 (InternalServerError): boom), but re-reading shows it no longer exists.",
            result);
    }

    /// <summary>US-0076 AK-6: delete answers 404 and the resource is not found → "does not exist", no ERROR.</summary>
    [Fact]
    public async Task Run_WhenDeleteReturns404AndNotFound_ReportsDoesNotExist()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw ApiError(HttpStatusCode.NotFound, "{\"detail\":\"Not found.\"}"),
            () => Task.FromResult(DeleteState.NotFound), CancellationToken.None);

        Assert.Equal("Invoice with ID 42 does not exist (nothing to delete).", result);
    }

    /// <summary>The status code is prefixed if the exception has one but the message does not mention it.</summary>
    [Fact]
    public async Task Run_WhenStatusOnlyOnException_PrefixesStatus()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway),
            () => Task.FromResult(DeleteState.NotFound), CancellationToken.None);

        Assert.Contains("(HTTP 502: HttpRequestException: bad gateway)", result);
    }

    /// <summary>EC-3: timeout during delete, resource gone → success with note (no status code available).</summary>
    [Fact]
    public async Task Run_WhenTimeoutAndGone_ReportsSuccessWithNote()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw new InvalidOperationException("Zeitüberschreitung"),
            () => Task.FromResult(DeleteState.NotFound), CancellationToken.None);

        Assert.Equal(
            "Invoice with ID 42 has been deleted. Note: the API reported an error while deleting " +
            "(InvalidOperationException: Zeitüberschreitung), but re-reading shows it no longer exists.",
            result);
    }

    /// <summary>AK-4: delete fails and the resource still exists → ERROR with status and message.</summary>
    [Fact]
    public async Task Run_WhenDeleteFailsAndStillExists_ReturnsError()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw ApiError(HttpStatusCode.BadRequest, "Invoice is final"),
            () => Task.FromResult(DeleteState.Exists), CancellationToken.None);

        Assert.Equal(
            "ERROR: Invoice with ID 42 was not deleted and still exists. " +
            "API error: HttpRequestException: HTTP 400 (BadRequest): Invoice is final",
            result);
    }

    /// <summary>AK-5: delete and re-read both fail → ERROR saying it is unclear whether it was deleted.</summary>
    [Fact]
    public async Task Run_WhenDeleteAndReadFail_ReturnsUnclearError()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw ApiError(HttpStatusCode.BadGateway, "gateway"),
            () => throw new InvalidOperationException("Netzwerkfehler"), CancellationToken.None);

        Assert.Equal(
            "ERROR: It is unclear whether Invoice with ID 42 was deleted. The API reported an error while deleting " +
            "(HttpRequestException: HTTP 502 (BadGateway): gateway), and re-reading failed as well " +
            "(InvalidOperationException: Netzwerkfehler).",
            result);
    }

    /// <summary>A rejected token means nothing was deleted: clear ERROR, no re-read.</summary>
    /// <param name="status">The HTTP status code of the rejection.</param>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Run_WhenAuthenticationFails_ReturnsNotDeletedWithoutReRead(int status)
    {
        var result = await VerifiedDelete.RunAsync(Invoice42, () => throw AuthError(status), NoReRead(), CancellationToken.None);

        Assert.Equal(
            $"ERROR: Invoice with ID 42 was not deleted. Authentication failed (HTTP {status}). Please check the API token.",
            result);
    }

    /// <summary>Non-ASCII digits after "HTTP" in the message neither throw nor count as a status code.</summary>
    [Fact]
    public async Task Run_WhenMessageHasNonAsciiDigits_DoesNotThrow()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw new InvalidOperationException("HTTP ٤٠٤ from proxy"),
            () => Task.FromResult(DeleteState.Exists), CancellationToken.None);

        Assert.Equal(
            "ERROR: Invoice with ID 42 was not deleted and still exists. API error: InvalidOperationException: HTTP ٤٠٤ from proxy",
            result);
    }

    /// <summary>Plural targets use plural grammar in every text.</summary>
    [Fact]
    public async Task Run_WithPluralTarget_UsesPluralGrammar()
    {
        var target = new DeleteTarget("Contact details with ID 7", Plural: true);

        var stillExists = await VerifiedDelete.RunAsync(target,
            () => throw ApiError(HttpStatusCode.Conflict, "in use"), () => Task.FromResult(DeleteState.Exists), CancellationToken.None);
        var unclear = await VerifiedDelete.RunAsync(target,
            () => throw ApiError(HttpStatusCode.Conflict, "in use"),
            () => throw new InvalidOperationException("x"), CancellationToken.None);

        Assert.StartsWith("ERROR: Contact details with ID 7 were not deleted and still exist. ", stillExists);
        Assert.StartsWith("ERROR: It is unclear whether Contact details with ID 7 were deleted. ", unclear);
    }

    /// <summary>EC-2: a cancelled delete is passed on; no re-read, no success message.</summary>
    [Fact]
    public async Task Run_WhenCancelled_RethrowsWithoutReRead()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            VerifiedDelete.RunAsync(Invoice42, () => throw new TaskCanceledException(), NoReRead(), cts.Token));
    }

    /// <summary>EC-2: cancellation during the re-read is passed on as well.</summary>
    [Fact]
    public async Task Run_WhenCancelledDuringReRead_Rethrows()
    {
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            VerifiedDelete.RunAsync(Invoice42,
                () => throw ApiError(HttpStatusCode.InternalServerError, "boom"),
                () => { cts.Cancel(); throw new TaskCanceledException(); },
                cts.Token));
    }

    /// <summary>US-0076 AK-16: any exception of the client is reported, none surfaces as the generic MCP error.</summary>
    [Fact]
    public async Task Run_WhenClientThrowsUnexpectedException_ReportsIt()
    {
        var result = await VerifiedDelete.RunAsync(Invoice42,
            () => throw new NullReferenceException("oops"), () => Task.FromResult(DeleteState.Exists), CancellationToken.None);

        Assert.Equal(
            "ERROR: Invoice with ID 42 was not deleted and still exists. API error: NullReferenceException: oops", result);
    }

    /// <summary>Missing arguments are rejected.</summary>
    [Fact]
    public async Task Run_WithNullArguments_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            VerifiedDelete.RunAsync(null!, () => Task.CompletedTask, () => Task.FromResult(DeleteState.NotFound), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            VerifiedDelete.RunAsync(Invoice42, null!, () => Task.FromResult(DeleteState.NotFound), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            VerifiedDelete.RunAsync(Invoice42, () => Task.CompletedTask, null!, CancellationToken.None));
    }

    // ---------- Wiring of the tools (AK-1 to AK-6) ----------

    /// <summary>delete_invoice deletes, re-reads the invoice after an error and reports success.</summary>
    [Fact]
    public async Task DeleteInvoice_IsWiredToVerifiedDelete()
    {
        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var tools = new InvoiceTools(mock.Object, CreateConfig());

        Assert.Equal("Invoice with ID 42 has been deleted.", await tools.DeleteInvoice(42, CancellationToken.None));

        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.BadRequest, "Invoice is final"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(new Invoice { Id = 42 });

        Assert.StartsWith("ERROR: Invoice with ID 42 was not deleted and still exists.",
            await tools.DeleteInvoice(42, CancellationToken.None));
        mock.Verify(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>delete_contact_details deletes, re-reads the contact details after an error and uses plural texts.</summary>
    [Fact]
    public async Task DeleteContactDetails_IsWiredToVerifiedDelete()
    {
        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var tools = new ContactDetailsTools(mock.Object);

        Assert.Equal("Contact details with ID 7 have been deleted.", await tools.DeleteContactDetails(7, CancellationToken.None));

        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.InternalServerError, "boom"));
        mock.Setup(c => c.GetContactDetailsAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync((ContactDetails?)null);

        Assert.StartsWith("Contact details with ID 7 have been deleted. Note:",
            await tools.DeleteContactDetails(7, CancellationToken.None));
        mock.Verify(c => c.GetContactDetailsAsync(7, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---------- AK-7 ----------

    /// <summary>Lists every <c>delete_*</c> MCP tool method of the server assembly.</summary>
    /// <returns>Tool name and method for each delete tool.</returns>
    public static IEnumerable<object[]> DeleteTools() =>
        typeof(InvoiceTools).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Select(m => (Method: m, Attr: m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Attr is not null && ToolName(x.Method, x.Attr!).StartsWith("delete_", StringComparison.Ordinal))
            .Select(x => new object[] { ToolName(x.Method, x.Attr!) });

    /// <summary>Returns the MCP tool name (explicit name or the method name in snake_case).</summary>
    /// <param name="method">The tool method.</param>
    /// <param name="attr">The tool attribute.</param>
    /// <returns>The tool name.</returns>
    private static string ToolName(MethodInfo method, McpServerToolAttribute attr) =>
        attr.Name ?? string.Concat(method.Name.Select((ch, i) =>
            i > 0 && char.IsUpper(ch) ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));

    /// <summary>The server exposes the expected number of delete tools (guards the reflection lookup).</summary>
    [Fact]
    public void DeleteTools_AreFound()
    {
        var names = DeleteTools().Select(o => (string)o[0]).ToList();
        Assert.Contains("delete_invoice", names);
        Assert.Contains("delete_contact_details", names);
        Assert.True(names.Count >= MinimumDeleteToolCount, $"Found only {names.Count} delete tools: {string.Join(", ", names)}");
    }

    /// <summary>
    /// AK-7: with a client that throws on every call, every <c>delete_*</c> tool answers with
    /// <c>ERROR:</c> instead of throwing (which would surface as the generic MCP error).
    /// </summary>
    /// <param name="toolName">The MCP tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteTools))]
    public async Task DeleteTool_WhenClientThrows_ReturnsErrorInsteadOfThrowing(string toolName)
    {
        var (type, method) = typeof(InvoiceTools).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(m => (t, m)))
            .Single(x => x.m.GetCustomAttribute<McpServerToolAttribute>() is { } a && ToolName(x.m, a) == toolName);

        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        var ctor = type.GetConstructors().Single();
        var ctorArgs = ctor.GetParameters()
            .Select(p => p.ParameterType == typeof(IEasyVereinApiClient) ? mock.Object : (object)CreateConfig())
            .ToArray();
        var instance = ctor.Invoke(ctorArgs);

        var args = method.GetParameters().Select(p =>
            p.ParameterType == typeof(CancellationToken) ? CancellationToken.None
            : p.ParameterType == typeof(long) ? 42L
            : p.ParameterType == typeof(int) ? 42
            : p.HasDefaultValue ? p.DefaultValue
            : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
            : null).ToArray();

        var result = await (Task<string>)method.Invoke(instance, args)!;

        Assert.StartsWith("ERROR:", result);
    }
}
