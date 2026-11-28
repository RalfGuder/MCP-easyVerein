using System.ComponentModel;
using System.Net;
using System.Reflection;
using System.Text.Json;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.ValueObjects;
using MCP.EasyVerein.Infrastructure.ApiClient;
using MCP.EasyVerein.Server.Tools;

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
        tools.CreateInvoice(invoiceNumber: "R-1", totalPrice: 10m, description: "Test",
            kind: kind, refNumber: null, paymentInformation: paymentInformation,
            actualCallStateName: null, callStateDelayDays: null, accnumber: null, guid: null, mode: null,
            offerStatus: null, receiver: null, relatedAddressId: null, relatedBookingIds: null,
            isReceipt: null, isDraft: null, ct: CancellationToken.None);

    /// <summary>Calls <c>update_invoice</c> with the given kind and payment information.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="kind">The kind argument.</param>
    /// <param name="paymentInformation">The payment information argument.</param>
    /// <returns>The tool result.</returns>
    private static Task<string> Update(InvoiceTools tools, string? kind, string? paymentInformation) =>
        tools.UpdateInvoice(id: InvoiceId, description: null, totalPrice: null, receiver: null,
            relatedAddressId: null, relatedBookingIds: null, kind: kind, paymentInformation: paymentInformation,
            isReceipt: null, isDraft: null, ct: CancellationToken.None);

    /// <summary>Calls <c>update_invoice</c> or <c>create_invoice</c> with the given kind and payment information.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    /// <param name="kind">The kind argument.</param>
    /// <param name="paymentInformation">The payment information argument.</param>
    /// <returns>The tool result.</returns>
    private static Task<string> Call(InvoiceTools tools, bool useUpdate, string? kind, string? paymentInformation) =>
        useUpdate ? Update(tools, kind, paymentInformation) : Create(tools, kind, paymentInformation);

    /// <summary>Asserts that a text contains every given code.</summary>
    /// <param name="text">The text to check.</param>
    /// <param name="codes">The codes that must appear.</param>
    private static void AssertContainsAll(string text, IEnumerable<string> codes)
    {
        foreach (var code in codes)
            Assert.Contains(code, text);
    }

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
        AssertContainsAll(text, InvoiceCodes.Kinds.Concat(InvoiceCodes.PaymentInformation));
        foreach (var wrong in new[] { "Balance", "Expense", "Selfissuedreceipt", "Nothing", "Cash", "Account", "Debit" })
            Assert.DoesNotContain(wrong, text);
    }

    /// <summary>The create_invoice description uses the plural "Supported kinds:", matching "Supported modes:".</summary>
    [Fact]
    public void CreateInvoice_Description_UsesPluralKinds()
    {
        Assert.Contains("Supported kinds:", DescriptionOf(nameof(InvoiceTools.CreateInvoice)));
    }

    /// <summary>AK-1: The kind and paymentInformation parameters of both tools list the API codes only.</summary>
    /// <param name="method">The tool method.</param>
    [Theory]
    [InlineData(nameof(InvoiceTools.CreateInvoice))]
    [InlineData(nameof(InvoiceTools.UpdateInvoice))]
    public void Parameters_Description_ListApiCodes(string method)
    {
        var kindText = DescriptionOf(method, "kind");
        AssertContainsAll(kindText, InvoiceCodes.Kinds);
        Assert.DoesNotContain("Expense", kindText);
        Assert.DoesNotContain("Selfissuedreceipt", kindText);

        var payText = DescriptionOf(method, "paymentInformation");
        AssertContainsAll(payText, InvoiceCodes.PaymentInformation);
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

    /// <summary>
    /// AK-5 / EC-2: Unknown values are rejected with ERROR, naming each invalid parameter, its value and
    /// all allowed values; no API call is made.
    /// </summary>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    /// <param name="kind">The kind argument.</param>
    /// <param name="paymentInformation">The payment information argument.</param>
    [Theory]
    [InlineData(false, "Ausgabe", null)]
    [InlineData(true, "Ausgabe", null)]
    [InlineData(true, "Spende", null)]
    [InlineData(false, null, "Bar")]
    [InlineData(true, null, "Bar")]
    [InlineData(false, "Ausgabe", "Bar")]
    [InlineData(true, "Ausgabe", "Bar")]
    public async Task UnknownValues_ReturnError_WithoutApiCall(bool useUpdate, string? kind, string? paymentInformation)
    {
        var handler = new RecordingHandler();
        var result = await Call(CreateTools(handler), useUpdate, kind, paymentInformation);

        Assert.StartsWith("ERROR:", result);
        if (kind is not null)
        {
            Assert.Contains("'kind'", result);
            Assert.Contains($"'{kind}'", result);
            AssertContainsAll(result, InvoiceCodes.Kinds);
        }
        if (paymentInformation is not null)
        {
            Assert.Contains("'paymentInformation'", result);
            Assert.Contains($"'{paymentInformation}'", result);
            AssertContainsAll(result, InvoiceCodes.PaymentInformation);
        }
        Assert.Empty(handler.Requests);
    }

    /// <summary>
    /// AK-6: Empty kind/paymentInformation (null, "", whitespace only, literal "null") count as missing.
    /// update_invoice leaves them out of the PATCH; create_invoice leaves them out of the POST, exactly as
    /// it always did for <c>null</c>. Both tools therefore treat empty values the same way.
    /// </summary>
    /// <param name="useUpdate">Whether to call update_invoice instead of create_invoice.</param>
    /// <param name="value">The empty value.</param>
    [Theory]
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(false, "   ")]
    [InlineData(false, "null")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    [InlineData(true, "null")]
    public async Task EmptyValues_OmittedFromRequest(bool useUpdate, string? value)
    {
        var handler = new RecordingHandler();
        var result = await Call(CreateTools(handler), useUpdate, value, value);

        Assert.DoesNotContain("ERROR", result);
        var (method, body) = Assert.Single(handler.Requests);
        Assert.Equal(useUpdate ? HttpMethod.Patch : HttpMethod.Post, method);
        Assert.False(HasProp(body, "kind"));
        Assert.False(HasProp(body, "paymentInformation"));
    }
}
