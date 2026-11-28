using MCP.EasyVerein.Domain.ValueObjects;

namespace MCP.EasyVerein.Domain.Tests;

/// <summary>Tests for <see cref="InvoiceCodes"/>, the allowed API codes of invoice kind and payment information (US-0072).</summary>
public class InvoiceCodesTests
{
    /// <summary>The expected kinds in API spelling.</summary>
    private static readonly string[] ExpectedKinds =
        { "balance", "donation", "membership", "revenue", "expense", "cancel", "credit", "selfIssuedReceipt" };

    /// <summary>The expected payment information values in API spelling.</summary>
    private static readonly string[] ExpectedPaymentInformation = { "nothing", "account", "debit", "cash" };

    /// <summary>Verifies the allowed kinds in API spelling.</summary>
    [Fact]
    public void Kinds_ContainsApiCodes()
    {
        Assert.Equal(ExpectedKinds, InvoiceCodes.Kinds);
    }

    /// <summary>Verifies the allowed payment information values in API spelling.</summary>
    [Fact]
    public void PaymentInformation_ContainsApiCodes()
    {
        Assert.Equal(ExpectedPaymentInformation, InvoiceCodes.PaymentInformation);
    }

    /// <summary>Verifies that the allowed lists cannot be changed by casting them to an array or list.</summary>
    [Fact]
    public void AllowedLists_AreNotWritable()
    {
        Assert.IsNotType<string[]>(InvoiceCodes.Kinds);
        Assert.IsNotType<string[]>(InvoiceCodes.PaymentInformation);
        Assert.True(((ICollection<string>)InvoiceCodes.Kinds).IsReadOnly);
        Assert.True(((ICollection<string>)InvoiceCodes.PaymentInformation).IsReadOnly);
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
    public void NormalizeKind_ReturnsApiCode(string input, string expected)
    {
        Assert.Equal(expected, InvoiceCodes.NormalizeKind(input));
    }

    /// <summary>Verifies that payment information values map to the API code.</summary>
    /// <param name="input">The caller's value.</param>
    /// <param name="expected">The expected API code.</param>
    [Theory]
    [InlineData("Nothing", "nothing")]
    [InlineData("CASH", "cash")]
    [InlineData("Account", "account")]
    [InlineData("dEbIt", "debit")]
    public void NormalizePaymentInformation_ReturnsApiCode(string input, string expected)
    {
        Assert.Equal(expected, InvoiceCodes.NormalizePaymentInformation(input));
    }

    /// <summary>Verifies that unknown kinds are not mapped.</summary>
    /// <param name="input">The caller's value.</param>
    [Theory]
    [InlineData("Ausgabe")]
    [InlineData("self issued receipt")]
    [InlineData("cash")]
    public void NormalizeKind_Unknown_ReturnsNull(string input)
    {
        Assert.Null(InvoiceCodes.NormalizeKind(input));
    }

    /// <summary>Verifies that unknown payment information values are not mapped.</summary>
    [Fact]
    public void NormalizePaymentInformation_Unknown_ReturnsNull()
    {
        Assert.Null(InvoiceCodes.NormalizePaymentInformation("Bar"));
    }

    /// <summary>Verifies that <see cref="InvoiceCodes.NormalizeKind"/> rejects <c>null</c>.</summary>
    [Fact]
    public void NormalizeKind_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => InvoiceCodes.NormalizeKind(null!));
    }

    /// <summary>Verifies that <see cref="InvoiceCodes.NormalizePaymentInformation"/> rejects <c>null</c>.</summary>
    [Fact]
    public void NormalizePaymentInformation_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => InvoiceCodes.NormalizePaymentInformation(null!));
    }
}
