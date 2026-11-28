using MCP.EasyVerein.Domain.ValueObjects;

namespace MCP.EasyVerein.Domain.Tests;

/// <summary>Tests for <see cref="InvoiceCodes"/>, the allowed API codes of invoice kind and payment information (US-0072).</summary>
public class InvoiceCodesTests
{
    /// <summary>Verifies the allowed kinds in API spelling.</summary>
    [Fact]
    public void Kinds_ContainsApiCodes()
    {
        Assert.Equal(
            new[] { "balance", "donation", "membership", "revenue", "expense", "cancel", "credit", "selfIssuedReceipt" },
            InvoiceCodes.Kinds);
    }

    /// <summary>Verifies the allowed payment information values in API spelling.</summary>
    [Fact]
    public void PaymentInformation_ContainsApiCodes()
    {
        Assert.Equal(new[] { "nothing", "account", "debit", "cash" }, InvoiceCodes.PaymentInformation);
    }

    /// <summary>Verifies that any casing and surrounding whitespace maps to the API code.</summary>
    /// <param name="input">The caller's value.</param>
    /// <param name="expected">The expected API code.</param>
    [Theory]
    [InlineData("Expense", "expense")]
    [InlineData("expense", "expense")]
    [InlineData(" expense ", "expense")]
    [InlineData("SELFISSUEDRECEIPT", "selfIssuedReceipt")]
    [InlineData("selfissuedreceipt", "selfIssuedReceipt")]
    [InlineData("Selfissuedreceipt", "selfIssuedReceipt")]
    public void Normalize_Kind_ReturnsApiCode(string input, string expected)
    {
        Assert.Equal(expected, InvoiceCodes.Normalize(input, InvoiceCodes.Kinds));
    }

    /// <summary>Verifies that payment information values map to the API code.</summary>
    /// <param name="input">The caller's value.</param>
    /// <param name="expected">The expected API code.</param>
    [Theory]
    [InlineData("Nothing", "nothing")]
    [InlineData("CASH", "cash")]
    [InlineData("Account", "account")]
    [InlineData("dEbIt", "debit")]
    public void Normalize_PaymentInformation_ReturnsApiCode(string input, string expected)
    {
        Assert.Equal(expected, InvoiceCodes.Normalize(input, InvoiceCodes.PaymentInformation));
    }

    /// <summary>Verifies that unknown values are not mapped.</summary>
    /// <param name="input">The caller's value.</param>
    [Theory]
    [InlineData("Ausgabe")]
    [InlineData("self issued receipt")]
    [InlineData("cash")]
    public void Normalize_UnknownKind_ReturnsNull(string input)
    {
        Assert.Null(InvoiceCodes.Normalize(input, InvoiceCodes.Kinds));
    }
}
