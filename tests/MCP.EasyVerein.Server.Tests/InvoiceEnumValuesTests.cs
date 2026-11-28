using System.ComponentModel;
using System.Net;
using System.Reflection;
using System.Text.Json;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Infrastructure.ApiClient;
using MCP.EasyVerein.Server.Tools;
using Moq;

namespace MCP.EasyVerein.Server.Tests;

/// <summary>
/// Tests for the invoice kind and payment information values of <c>create_invoice</c> and
/// <c>update_invoice</c> (US-0072): documented in API spelling, accepted in any casing,
/// unknown values rejected before any API call.
/// </summary>
public class InvoiceEnumValuesTests
{
    /// <summary>The ID of the invoice used in update tests.</summary>
    private const long InvoiceId = 607989039;

    /// <summary>All allowed kinds in API spelling.</summary>
    private static readonly string[] Kinds =
        { "balance", "donation", "membership", "revenue", "expense", "cancel", "credit", "selfIssuedReceipt" };

    /// <summary>All allowed payment information values in API spelling.</summary>
    private static readonly string[] PaymentInfos = { "nothing", "account", "debit", "cash" };

    /// <summary>Creates a v2.0 configuration.</summary>
    /// <returns>The configuration.</returns>
    private static EasyVereinConfiguration CreateConfig() => new()
    {
        ApiKey = "test",
        ApiUrl = "https://easyverein.com/api",
        ApiVersion = "v2.0"
    };

    /// <summary>A handler that records every request body and answers with a fixed invoice.</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        /// <summary>Gets the recorded requests as (method, body) pairs.</summary>
        public List<(HttpMethod Method, string Body)> Requests { get; } = new();

        /// <summary>Records the request and returns an invoice JSON.</summary>
        /// <param name="request">The HTTP request.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A 200 response with an invoice.</returns>
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, body));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"id\": {InvoiceId}}}", System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    /// <summary>Creates the tools over a real API client with the recording handler.</summary>
    /// <param name="handler">The recording handler.</param>
    /// <returns>The invoice tools.</returns>
    private static InvoiceTools CreateTools(RecordingHandler handler)
    {
        var config = CreateConfig();
        var client = new EasyVereinApiClient(new HttpClient(handler), config);
        return new InvoiceTools(client, config);
    }

    /// <summary>Calls <c>create_invoice</c> with the given kind and payment information.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="kind">The kind argument.</param>
    /// <param name="paymentInformation">The payment information argument.</param>
    /// <returns>The tool result.</returns>
    private static Task<string> Create(InvoiceTools tools, string? kind, string? paymentInformation) =>
        tools.CreateInvoice("R-1", 10m, "Test", kind, null, paymentInformation, null, null, null, null,
            null, null, null, null, null, null, null, CancellationToken.None);

    /// <summary>Calls <c>update_invoice</c> with the given kind and payment information.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="kind">The kind argument.</param>
    /// <param name="paymentInformation">The payment information argument.</param>
    /// <returns>The tool result.</returns>
    private static Task<string> Update(InvoiceTools tools, string? kind, string? paymentInformation) =>
        tools.UpdateInvoice(InvoiceId, null, null, null, null, null, kind, paymentInformation, null, null,
            CancellationToken.None);

    /// <summary>Reads a string property from a JSON body.</summary>
    /// <param name="body">The JSON body.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or <c>null</c> if the property is missing.</returns>
    private static string? Prop(string body, string name)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <summary>Checks whether a JSON body contains a property.</summary>
    /// <param name="body">The JSON body.</param>
    /// <param name="name">The property name.</param>
    /// <returns><c>true</c> if present.</returns>
    private static bool HasProp(string body, string name)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty(name, out _);
    }

    /// <summary>Gets the description of a tool method or of one of its parameters.</summary>
    /// <param name="method">The method name.</param>
    /// <param name="parameter">The parameter name, or <c>null</c> for the method itself.</param>
    /// <returns>The description text.</returns>
    private static string DescriptionOf(string method, string? parameter = null)
    {
        var m = typeof(InvoiceTools).GetMethod(method)!;
        ICustomAttributeProvider target = parameter is null
            ? m
            : m.GetParameters().Single(p => p.Name == parameter);
        var attr = target.GetCustomAttributes(typeof(DescriptionAttribute), false).Cast<DescriptionAttribute>().SingleOrDefault();
        return attr?.Description ?? "";
    }

    /// <summary>AK-1: The create_invoice description lists all values in API spelling only.</summary>
    [Fact]
    public void CreateInvoice_Description_ListsApiCodes()
    {
        var text = DescriptionOf(nameof(InvoiceTools.CreateInvoice));
        foreach (var code in Kinds.Concat(PaymentInfos))
            Assert.Contains(code, text);
        foreach (var wrong in new[] { "Balance", "Expense", "Selfissuedreceipt", "Nothing", "Cash", "Account", "Debit" })
            Assert.DoesNotContain(wrong, text);
    }

    /// <summary>AK-1: The kind and paymentInformation parameters of both tools list the API codes only.</summary>
    /// <param name="method">The tool method.</param>
    [Theory]
    [InlineData(nameof(InvoiceTools.CreateInvoice))]
    [InlineData(nameof(InvoiceTools.UpdateInvoice))]
    public void Parameters_Description_ListApiCodes(string method)
    {
        var kindText = DescriptionOf(method, "kind");
        foreach (var code in Kinds)
            Assert.Contains(code, kindText);
        Assert.DoesNotContain("Expense", kindText);
        Assert.DoesNotContain("Selfissuedreceipt", kindText);

        var payText = DescriptionOf(method, "paymentInformation");
        foreach (var code in PaymentInfos)
            Assert.Contains(code, payText);
        Assert.DoesNotContain("Nothing", payText);
        Assert.DoesNotContain("Cash", payText);
    }

    /// <summary>AK-2: create_invoice sends Expense/Nothing as expense/nothing.</summary>
    [Fact]
    public async Task CreateInvoice_CapitalizedValues_SendsApiCodes()
    {
        var handler = new RecordingHandler();
        var result = await Create(CreateTools(handler), "Expense", "Nothing");

        Assert.DoesNotContain("ERROR", result);
        var (method, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("expense", Prop(body, "kind"));
        Assert.Equal("nothing", Prop(body, "paymentInformation"));
    }

    /// <summary>AK-3 / EC-1 / EC-3: kind is mapped to its API code regardless of casing and whitespace.</summary>
    /// <param name="input">The kind argument.</param>
    /// <param name="expected">The expected sent kind.</param>
    [Theory]
    [InlineData("SELFISSUEDRECEIPT", "selfIssuedReceipt")]
    [InlineData("selfissuedreceipt", "selfIssuedReceipt")]
    [InlineData(" expense ", "expense")]
    [InlineData("expense", "expense")]
    [InlineData("selfIssuedReceipt", "selfIssuedReceipt")]
    public async Task CreateInvoice_Kind_SendsApiCode(string input, string expected)
    {
        var handler = new RecordingHandler();
        await Create(CreateTools(handler), input, null);

        var (_, body) = Assert.Single(handler.Requests);
        Assert.Equal(expected, Prop(body, "kind"));
    }

    /// <summary>AK-4: update_invoice sends Revenue/CASH as revenue/cash in the PATCH body.</summary>
    [Fact]
    public async Task UpdateInvoice_CapitalizedValues_PatchContainsApiCodes()
    {
        var handler = new RecordingHandler();
        var result = await Update(CreateTools(handler), "Revenue", "CASH");

        Assert.DoesNotContain("ERROR", result);
        var (method, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, method);
        Assert.Equal("revenue", Prop(body, "kind"));
        Assert.Equal("cash", Prop(body, "paymentInformation"));
    }

    /// <summary>AK-5: An unknown kind is rejected with ERROR, the parameter, the value and all allowed values; no API call.</summary>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownKind_ReturnsError_WithoutApiCall(bool useUpdate)
    {
        var handler = new RecordingHandler();
        var tools = CreateTools(handler);
        var result = useUpdate ? await Update(tools, "Ausgabe", null) : await Create(tools, "Ausgabe", null);

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("kind", result);
        Assert.Contains("Ausgabe", result);
        foreach (var code in Kinds)
            Assert.Contains(code, result);
        Assert.Empty(handler.Requests);
    }

    /// <summary>AK-5: An unknown payment information is rejected with all allowed values; no API call.</summary>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownPaymentInformation_ReturnsError_WithoutApiCall(bool useUpdate)
    {
        var handler = new RecordingHandler();
        var tools = CreateTools(handler);
        var result = useUpdate ? await Update(tools, null, "Bar") : await Create(tools, null, "Bar");

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("paymentInformation", result);
        Assert.Contains("Bar", result);
        foreach (var code in PaymentInfos)
            Assert.Contains(code, result);
        Assert.Empty(handler.Requests);
    }

    /// <summary>EC-2: Both values invalid → one message naming both parameters with their allowed values; no API call.</summary>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothInvalid_ReturnsCombinedError(bool useUpdate)
    {
        var handler = new RecordingHandler();
        var tools = CreateTools(handler);
        var result = useUpdate ? await Update(tools, "Ausgabe", "Bar") : await Create(tools, "Ausgabe", "Bar");

        Assert.StartsWith("ERROR:", result);
        Assert.Contains("'kind'", result);
        Assert.Contains("'paymentInformation'", result);
        Assert.Contains("Ausgabe", result);
        Assert.Contains("Bar", result);
        foreach (var code in Kinds.Concat(PaymentInfos))
            Assert.Contains(code, result);
        Assert.Empty(handler.Requests);
    }

    /// <summary>AK-6: update_invoice leaves empty kind/paymentInformation out of the PATCH.</summary>
    /// <param name="value">The empty value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    public async Task UpdateInvoice_EmptyValues_OmittedFromPatch(string? value)
    {
        var handler = new RecordingHandler();
        var result = await Update(CreateTools(handler), value, value);

        Assert.DoesNotContain("ERROR", result);
        var (_, body) = Assert.Single(handler.Requests);
        Assert.False(HasProp(body, "kind"));
        Assert.False(HasProp(body, "paymentInformation"));
    }

    /// <summary>AK-6: create_invoice passes empty kind/paymentInformation through unchanged, as before.</summary>
    /// <param name="value">The empty value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateInvoice_EmptyValues_PassedThroughUnchanged(string? value)
    {
        var mock = new Mock<IEasyVereinApiClient>();
        Invoice? captured = null;
        mock.Setup(c => c.CreateInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
            .Callback<Invoice, CancellationToken>((inv, _) => captured = inv)
            .ReturnsAsync(new Invoice { Id = 1 });

        var result = await new InvoiceTools(mock.Object, CreateConfig()).CreateInvoice(
            "R-1", 10m, "Test", value, null, value, null, null, null, null,
            null, null, null, null, null, null, null, CancellationToken.None);

        Assert.DoesNotContain("ERROR", result);
        Assert.NotNull(captured);
        Assert.Equal(value, captured!.Kind);
        Assert.Equal(value, captured.PaymentInformation);
    }
}
