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
/// Tests for US-0073: <c>delete_invoice</c> and <c>delete_contact_details</c> report the actual state
/// after a failed delete, and no <c>delete_*</c> tool surfaces the generic MCP error.
/// </summary>
public class DeleteVerificationTests
{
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

    // ---------- Invoice ----------

    /// <summary>AK-1/AK-2: a successful delete reports success without re-reading.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenDeleteSucceeds_ReportsSuccess()
    {
        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.Equal("Invoice with ID 42 has been deleted.", result);
        mock.Verify(c => c.GetInvoiceAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>AK-3: delete fails, re-read says not found → success with a note naming status and message.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenDeleteFailsAndInvoiceGone_ReportsSuccessWithNote()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.InternalServerError, "boom"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync((Invoice?)null);

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.StartsWith("Invoice with ID 42 has been deleted.", result);
        Assert.DoesNotContain("ERROR", result);
        Assert.Contains("500", result);
        Assert.Contains("boom", result);
        Assert.Contains("Note:", result);
    }

    /// <summary>EC-1: delete answers 404 and the invoice is gone → success, note names 404.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenDeleteReturns404AndInvoiceGone_ReportsSuccessWith404()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.NotFound, "{\"detail\":\"Not found.\"}"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync((Invoice?)null);

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.StartsWith("Invoice with ID 42 has been deleted.", result);
        Assert.Contains("404", result);
    }

    /// <summary>EC-3: timeout during delete, invoice gone → success with note (no status code available).</summary>
    [Fact]
    public async Task DeleteInvoice_WhenTimeoutAndInvoiceGone_ReportsSuccessWithNote()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Zeitüberschreitung: Die easyVerein-API hat nicht rechtzeitig geantwortet."));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync((Invoice?)null);

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.StartsWith("Invoice with ID 42 has been deleted.", result);
        Assert.Contains("Zeitüberschreitung", result);
    }

    /// <summary>AK-4: delete fails and the invoice still exists → ERROR with status and message.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenDeleteFailsAndInvoiceStillExists_ReturnsError()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.BadRequest, "Invoice is final"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(new Invoice { Id = 42 });

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("400", result);
        Assert.Contains("Invoice is final", result);
        Assert.Contains("still exists", result);
    }

    /// <summary>AK-5: delete and re-read both fail → ERROR saying it is unclear whether it was deleted.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenDeleteAndReadFail_ReturnsUnclearError()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.BadGateway, "gateway"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Netzwerkfehler"));

        var result = await new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("unclear whether", result);
        Assert.Contains("502", result);
        Assert.Contains("gateway", result);
        Assert.Contains("Netzwerkfehler", result);
    }

    /// <summary>EC-2: a cancelled delete is passed on; no re-read, no success message.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenCancelled_RethrowsWithoutReRead()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, cts.Token));
        mock.Verify(c => c.GetInvoiceAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>EC-2: cancellation during the re-read is passed on as well.</summary>
    [Fact]
    public async Task DeleteInvoice_WhenCancelledDuringReRead_Rethrows()
    {
        using var cts = new CancellationTokenSource();
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.InternalServerError, "boom"));
        mock.Setup(c => c.GetInvoiceAsync(42, It.IsAny<CancellationToken>()))
            .Callback(() => cts.Cancel())
            .ThrowsAsync(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new InvoiceTools(mock.Object, CreateConfig()).DeleteInvoice(42, cts.Token));
    }

    // ---------- ContactDetails (AK-6) ----------

    /// <summary>AK-6/AK-1: a successful delete of contact details reports success.</summary>
    [Fact]
    public async Task DeleteContactDetails_WhenDeleteSucceeds_ReportsSuccess()
    {
        var mock = new Mock<IEasyVereinApiClient>(MockBehavior.Strict);
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await new ContactDetailsTools(mock.Object).DeleteContactDetails(7, CancellationToken.None);

        Assert.Equal("Contact details with ID 7 have been deleted.", result);
    }

    /// <summary>AK-6/AK-3: delete fails, contact details gone → success with note.</summary>
    [Fact]
    public async Task DeleteContactDetails_WhenDeleteFailsAndGone_ReportsSuccessWithNote()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.InternalServerError, "boom"));
        mock.Setup(c => c.GetContactDetailsAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync((ContactDetails?)null);

        var result = await new ContactDetailsTools(mock.Object).DeleteContactDetails(7, CancellationToken.None);

        Assert.StartsWith("Contact details with ID 7 have been deleted.", result);
        Assert.Contains("Note:", result);
        Assert.Contains("500", result);
        Assert.Contains("boom", result);
    }

    /// <summary>AK-6/AK-4: delete fails, contact details still exist → ERROR.</summary>
    [Fact]
    public async Task DeleteContactDetails_WhenDeleteFailsAndStillExists_ReturnsError()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(ApiError(HttpStatusCode.Conflict, "in use"));
        mock.Setup(c => c.GetContactDetailsAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(new ContactDetails { Id = 7 });

        var result = await new ContactDetailsTools(mock.Object).DeleteContactDetails(7, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("409", result);
        Assert.Contains("in use", result);
        Assert.Contains("still exist", result);
    }

    /// <summary>AK-6/AK-5: delete and re-read fail → ERROR "unclear whether".</summary>
    [Fact]
    public async Task DeleteContactDetails_WhenDeleteAndReadFail_ReturnsUnclearError()
    {
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Authentifizierung fehlgeschlagen (HTTP 401)."));
        mock.Setup(c => c.GetContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Authentifizierung fehlgeschlagen (HTTP 401)."));

        var result = await new ContactDetailsTools(mock.Object).DeleteContactDetails(7, CancellationToken.None);

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("unclear whether", result);
        Assert.Contains("401", result);
    }

    /// <summary>AK-6/EC-2: cancelled delete of contact details is passed on.</summary>
    [Fact]
    public async Task DeleteContactDetails_WhenCancelled_Rethrows()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var mock = new Mock<IEasyVereinApiClient>();
        mock.Setup(c => c.DeleteContactDetailsAsync(7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new ContactDetailsTools(mock.Object).DeleteContactDetails(7, cts.Token));
        mock.Verify(c => c.GetContactDetailsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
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
        Assert.True(names.Count >= 22, $"Found only {names.Count} delete tools: {string.Join(", ", names)}");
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
