using System.Net;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Infrastructure.ApiClient;

namespace MCP.EasyVerein.Infrastructure.Tests;

/// <summary>
/// Tests for US-0073: how the API client handles DELETE responses of invoices and contact details.
/// </summary>
public class DeleteResponseTests
{
    /// <summary>Creates a client that uses the given handler.</summary>
    /// <param name="handler">The fake HTTP handler.</param>
    /// <returns>The API client.</returns>
    private static EasyVereinApiClient CreateClient(HttpMessageHandler handler)
    {
        var config = new EasyVereinConfiguration
        {
            ApiKey = "test-key",
            ApiUrl = "https://easyverein.com/api",
            ApiVersion = "v2.0"
        };
        return new EasyVereinApiClient(new HttpClient(handler), config);
    }

    /// <summary>AK-1/AK-2: 204 without body and 200 with empty, JSON or non-JSON body count as success.</summary>
    /// <param name="status">The DELETE status code.</param>
    /// <param name="body">The DELETE body.</param>
    [Theory]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "{\"detail\":\"deleted\"}")]
    [InlineData(HttpStatusCode.OK, "<html>ok</html>")]
    public async Task DeleteInvoiceAndContactDetails_WithSuccessStatus_DoNotThrow(HttpStatusCode status, string body)
    {
        var handler = new CapturingFakeHttpHandler(status, body);
        var client = CreateClient(handler);

        await client.DeleteInvoiceAsync(42);
        Assert.EndsWith("/invoice/42", handler.LastRequestUri!.AbsolutePath);
        Assert.Equal(HttpMethod.Delete, handler.LastRequestMethod);

        await client.DeleteContactDetailsAsync(7);
        Assert.EndsWith("/contact-details/7", handler.LastRequestUri!.AbsolutePath);
    }

    /// <summary>An error status throws an <see cref="HttpRequestException"/> that carries the status code.</summary>
    [Fact]
    public async Task DeleteInvoice_WithErrorStatus_ThrowsWithStatusCode()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.InternalServerError, "boom"));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.DeleteInvoiceAsync(42));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Contains("HTTP 500", ex.Message);
        Assert.Contains("boom", ex.Message);
    }
}
