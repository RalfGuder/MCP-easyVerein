using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Domain.ValueObjects;
using ModelContextProtocol.Server;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// MCP tools for managing invoices via the easyVerein API.
/// </summary>
[McpServerToolType]
public sealed class InvoiceTools(IEasyVereinApiClient client, EasyVereinConfiguration config)
{
    /// <summary>
    /// Lists all invoices from the easyVerein API with automatic pagination.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A JSON string containing all invoices, or an error message.</returns>
    [McpServerTool(Name = "list_invoices"), Description("List all invoices. Paged: limit (1-100, default 50) and page (from 1); the response holds items, totalCount and hasMore - request the next page while hasMore is true.")]
    public async Task<string> ListInvoices(
        [Description("Entries per page (1-100, default 50)")] int limit = PageRequest.DefaultLimit,
        [Description("Page number, starting at 1 (default 1)")] int page = PageRequest.FirstPage,
        CancellationToken ct = default)
    {
        try
        {
            var invoices = await client.GetInvoicesAsync(ToolJson.ToPageRequest(limit, page), ct);
            return ToolJson.SerializePage(invoices);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.List("invoices"), ex);
        }
    }

    /// <summary>
    /// Retrieves a single invoice by its unique identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the invoice.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A JSON string of the invoice, or a not-found message.</returns>
    [McpServerTool(Name = "get_invoice"), Description("Retrieve an invoice by its ID")]
    public async Task<string> GetInvoice(long id, CancellationToken ct)
    {
        try
        {
            var invoice = await client.GetInvoiceAsync(id, ct);
            return invoice != null
                ? ToolJson.Serialize(invoice)
                : ToolError.NotFound("Invoice", id);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Load("Invoice", id), ex);
        }
    }

    /// <summary>
    /// Creates a new invoice in easyVerein.
    /// </summary>
    /// <param name="invoiceNumber">The invoice number.</param>
    /// <param name="totalPrice">The total price of the invoice.</param>
    /// <param name="description">Payment description / statement text.</param>
    /// <param name="kind">Invoice kind. Allowed (any casing): see <see cref="InvoiceCodes.Kinds"/>.</param>
    /// <param name="refNumber">Invoice-specific reference number.</param>
    /// <param name="paymentInformation">Payment information. Allowed (any casing): see <see cref="InvoiceCodes.PaymentInformation"/>.</param>
    /// <param name="actualCallStateName">Name of the current dunning/call state.</param>
    /// <param name="callStateDelayDays">Delay in days for the current dunning state.</param>
    /// <param name="accnumber">DATEV account number.</param>
    /// <param name="guid">DATEV invoice GUID.</param>
    /// <param name="mode">Invoice mode (e.g. 'invoice', 'offer', 'offer_template').</param>
    /// <param name="offerStatus">Offer status (only relevant when mode is an offer variant).</param>
    /// <param name="receiver">Free-text receiver/payee for the invoice.</param>
    /// <param name="relatedAddressId">Numeric ID of the related contact-details entry; the tool builds the full resource URL.</param>
    /// <param name="relatedBookingIds">Optional numeric IDs of related bookings; the tool builds the full resource URLs.</param>
    /// <param name="isReceipt">If <c>true</c>, mark this invoice as a receipt (Beleg).</param>
    /// <param name="isDraft">If <c>true</c>, create the invoice as a draft.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A JSON string of the created invoice.</returns>
    [McpServerTool(Name = "create_invoice"), Description("Creates a new invoice and returns the new entry, or responds an error if something fails. Supported kinds: " + KindValues + ". Supported paymentInformation: " + PaymentInformationValues + ". Casing is ignored; unknown values are rejected before calling the API. Supported modes: invoice, offer, offer_template. Supports optional receiver, relatedAddressId, relatedBookingIds, isReceipt, isDraft.")]
    public async Task<string> CreateInvoice(
        string? invoiceNumber,
        decimal totalPrice,
        string? description,
        [Description("Invoice kind: " + KindValues + " (casing ignored)")] string? kind,
        string? refNumber,
        [Description("Payment information: " + PaymentInformationValues + " (casing ignored)")] string? paymentInformation,
        string? actualCallStateName,
        int? callStateDelayDays,
        int? accnumber,
        string? guid,
        string? mode,
        string? offerStatus,
        string? receiver,
        long? relatedAddressId,
        long[]? relatedBookingIds,
        bool? isReceipt,
        bool? isDraft,
        CancellationToken ct)
    {
        try
        {
            var codes = NormalizeCodes(kind, paymentInformation);
            if (codes.Error is not null)
                return codes.Error;

            var invoice = new Invoice
            {
                InvoiceNumber = invoiceNumber,
                TotalPrice = totalPrice,
                Description = description,
                Kind = codes.Kind,
                RefNumber = refNumber,
                PaymentInformation = codes.PaymentInformation,
                ActualCallStateName = actualCallStateName,
                CallStateDelayDays = callStateDelayDays,
                AccountNumber = accnumber,
                Guid = guid,
                Mode = mode,
                OfferStatus = offerStatus,
                Receiver = receiver,
                RelatedAddress = relatedAddressId.HasValue
                    ? $"{config.GetVersionedBaseUrl()}/contact-details/{relatedAddressId.Value}"
                    : null,
                RelatedBookings = relatedBookingIds?
                    .Select(id => $"{config.GetVersionedBaseUrl()}/booking/{id}")
                    .ToList(),
                IsReceipt = isReceipt ?? false,
                IsDraft = isDraft ?? false
            };
            var created = await client.CreateInvoiceAsync(invoice, ct);
            return ToolJson.Serialize(created);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Create("invoice"), ex);
        }

    }

    /// <summary>
    /// Updates an existing invoice. Only the provided fields are modified (PATCH semantics).
    /// </summary>
    /// <param name="id">The unique identifier of the invoice to update.</param>
    /// <param name="description">New description.</param>
    /// <param name="totalPrice">New total price.</param>
    /// <param name="receiver">New receiver text.</param>
    /// <param name="relatedAddressId">New related-address ID; the tool builds the full resource URL.</param>
    /// <param name="relatedBookingIds">New related bookings (numeric IDs); the tool builds the full resource URLs.</param>
    /// <param name="kind">New invoice kind. Allowed (any casing): see <see cref="InvoiceCodes.Kinds"/>.</param>
    /// <param name="paymentInformation">New payment information. Allowed (any casing): see <see cref="InvoiceCodes.PaymentInformation"/>.</param>
    /// <param name="isReceipt">New isReceipt flag.</param>
    /// <param name="isDraft">New isDraft flag (set to <c>false</c> to finalize a draft).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A JSON string of the updated invoice, or an error message.</returns>
    [McpServerTool(Name = "update_invoice"), Description("Update an invoice (only provided fields are changed). Use this to finalize drafts (isDraft=false) or link to bookings (relatedBookingIds). Linking bookings via relatedBookingIds usually settles the payment, also for finalized invoices. The tool then re-reads the invoice; the response ends with a WARNING line only if paymentDifference remains non-zero (e.g. partial payment or different amount) or if the settlement could not be checked.")]
    public async Task<string> UpdateInvoice(
        [Description("The ID of the invoice to update")] long id,
        [Description("New description")] string? description,
        [Description("New total price")] decimal? totalPrice,
        [Description("New receiver text")] string? receiver,
        [Description("New related-address ID (numeric, optional)")] long? relatedAddressId,
        [Description("New related bookings (numeric IDs, optional)")] long[]? relatedBookingIds,
        [Description("New invoice kind: " + KindValues + " (casing ignored)")] string? kind,
        [Description("New payment information: " + PaymentInformationValues + " (casing ignored)")] string? paymentInformation,
        [Description("New isReceipt flag")] bool? isReceipt,
        [Description("New isDraft flag (set to false to finalize a draft)")] bool? isDraft,
        CancellationToken ct)
    {
        try
        {
            var codes = NormalizeCodes(kind, paymentInformation);
            if (codes.Error is not null)
                return codes.Error;

            var patch = new Dictionary<string, object>();
            if (HasValue(description)) patch[InvoiceFields.Description] = description!;
            if (totalPrice.HasValue) patch[InvoiceFields.TotalPrice] = totalPrice.Value;
            if (HasValue(receiver)) patch[InvoiceFields.Receiver] = receiver!;
            if (relatedAddressId.HasValue)
                patch[InvoiceFields.RelatedAddress] = $"{config.GetVersionedBaseUrl()}/contact-details/{relatedAddressId.Value}";
            if (relatedBookingIds is not null)
                patch[InvoiceFields.RelatedBookings] = relatedBookingIds
                    .Select(b => $"{config.GetVersionedBaseUrl()}/booking/{b}")
                    .ToList();
            if (codes.Kind is not null) patch[InvoiceFields.Kind] = codes.Kind;
            if (codes.PaymentInformation is not null) patch[InvoiceFields.PaymentInformation] = codes.PaymentInformation;
            if (isReceipt.HasValue) patch[InvoiceFields.IsReceipt] = isReceipt.Value;
            if (isDraft.HasValue) patch[InvoiceFields.IsDraft] = isDraft.Value;

            var updated = await client.UpdateInvoiceAsync(id, patch, ct);
            var json = ToolJson.Serialize(updated);
            if (relatedBookingIds is not { Length: > 0 } || updated.IsDraft == true)
                return json;

            return $"{json}{await CheckSettlementAsync(id, ct)}";
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Update("Invoice", id), ex);
        }
    }

    /// <summary>
    /// Re-reads an invoice after bookings were linked and checks whether the payment is settled.
    /// </summary>
    /// <param name="id">The ID of the invoice to re-read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// An empty string if <c>paymentDifference</c> is 0; otherwise a newline followed by a single
    /// <c>WARNING:</c> line (open amount, or settlement could not be checked).
    /// </returns>
    private async Task<string> CheckSettlementAsync(long id, CancellationToken ct)
    {
        Invoice? reread;
        try
        {
            reread = await client.GetInvoiceAsync(id, ct);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return $"\nWARNING: Bookings linked, but the settlement could not be checked (re-reading the invoice failed: {SingleLine(ToolError.Describe(ex))}). " +
                   "Check amounts and assignment in the easyVerein web interface.";
        }

        if (reread is null)
            return "\nWARNING: Bookings linked, but the settlement could not be checked (re-reading the invoice returned no invoice). " +
                   "Check amounts and assignment in the easyVerein web interface.";

        var openAmount = reread.PaymentDifference ?? 0m;
        return openAmount == 0m
            ? string.Empty
            : $"\nWARNING: Bookings linked, but the payment is not fully settled (paymentDifference {openAmount.ToString(CultureInfo.InvariantCulture)}). " +
              "Possible reasons: partial payment or a different amount. Check amounts and assignment in the easyVerein web interface.";
    }

    /// <summary>
    /// Collapses line breaks so that a message fits into a single WARNING line.
    /// </summary>
    /// <param name="text">The text to collapse.</param>
    /// <returns>The text without line breaks.</returns>
    private static string SingleLine(string text) =>
        text.Replace("\r", " ").Replace("\n", " ").Trim();

    /// <summary>
    /// Creates a complete receipt (invoice + one item) and links it to a booking in one MCP call.
    /// Orchestrates: POST /invoice (draft) - POST /invoice-item - PATCH /invoice (finalize + relatedBookings).
    /// </summary>
    /// <param name="bookingId">The ID of the booking this receipt should be linked to.</param>
    /// <param name="billingAccountId">Billing-account ID for the position.</param>
    /// <param name="sphere">SKR42 sphere for the position.</param>
    /// <param name="costCentre">Cost centre / Kostenstelle for the position.</param>
    /// <param name="title">Optional title for the position (defaults to a generated one).</param>
    /// <param name="description">Optional description for the position and the invoice (defaults to the booking description).</param>
    /// <param name="receiver">Optional receiver override (defaults to the booking's receiver).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A JSON string of the finalized invoice, or an error message.</returns>
    [McpServerTool(Name = "create_receipt"), Description("High-level: creates a receipt invoice with one position and links it to an existing booking. Use this when classifying a booking that has no auto-generated receipt. Amount + receiver are taken from the booking. The receipt date is the booking date unless 'date' is given.")]
    public async Task<string> CreateReceipt(
        [Description("The ID of the booking this receipt should be linked to (numeric)")] long bookingId,
        [Description("Billing-account ID for the position (numeric)")] long billingAccountId,
        [Description("SKR42 sphere for the position (1=ideell, 2=Vermoegensverwaltung, 3=Zweckbetrieb, 4=wGB, 9=unkategorisiert)")] int sphere,
        [Description("Cost centre / Kostenstelle for the position")] string costCentre,
        [Description("Optional title for the position (defaults to a generated one)")] string? title,
        [Description("Optional description for the position and the invoice (defaults to the booking description)")] string? description,
        [Description("Optional receiver override (defaults to the booking's counterpart IBAN/BIC)")] string? receiver,
        [Description("Optional receipt date (yyyy-MM-dd, e.g. the date on the till receipt); defaults to the booking date")] string? date = null,
        CancellationToken ct = default)
    {
        try
        {
            DateOnly? requestedDate = null;
            if (HasValue(date))
            {
                if (!DateOnly.TryParseExact(date, ReceiptDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    return $"{ErrorPrefix}Invalid date '{date}'. Expected format {ReceiptDateFormat} (e.g. 2026-07-09).";
                requestedDate = parsed;
            }

            // 1. Load the booking to determine amount, kind (expense/revenue), receiver, description.
            var booking = await client.GetBookingAsync(bookingId, ct);
            if (booking is null)
                return $"{ErrorPrefix}Booking with ID {bookingId} not found.";

            var receiptDate = requestedDate ?? ToBerlinCalendarDay(booking.Date);
            if (receiptDate is null)
                return $"{ErrorPrefix}Booking {bookingId} has no date. Pass 'date' ({ReceiptDateFormat}) to set the receipt date.";

            var amount = booking.Amount ?? 0m;
            var absAmount = Math.Abs(amount);
            var kind = amount < 0m ? "expense" : "revenue";
            var resolvedReceiver = HasValue(receiver) ? receiver : booking.Receiver;
            if (!HasValue(resolvedReceiver))
                return ErrorPrefix + "Receiver could not be resolved (neither parameter nor booking.Receiver set).";

            var resolvedDescription = HasValue(description) ? description : booking.Description;
            var resolvedTitle = HasValue(title) ? title : $"Rechnung zur Buchung {bookingId} vom {(booking.Date?.ToString("dd.MM.yyyy") ?? "?")}";

            // 2. Create draft invoice.
            var draft = new Invoice
            {
                Kind = kind,
                TotalPrice = absAmount,
                Description = resolvedDescription,
                Receiver = resolvedReceiver,
                PaymentInformation = "nothing",
                Mode = "invoice",
                IsReceipt = true,
                IsDraft = true
            };
            var createdInvoice = await client.CreateInvoiceAsync(draft, ct);

            // 3. Create one invoice-item with classification.
            var item = new InvoiceItem
            {
                RelatedInvoice = $"{config.GetVersionedBaseUrl()}/invoice/{createdInvoice.Id}",
                Title = resolvedTitle,
                Quantity = 1m,
                UnitPrice = absAmount,
                Description = resolvedDescription,
                TaxRate = 0m,
                Gross = false,
                BillingAccount = $"{config.GetVersionedBaseUrl()}/billing-account/{billingAccountId}",
                Sphere = sphere,
                CostCentre = costCentre
            };
            await client.CreateInvoiceItemAsync(item, ct);

            // 4. Finalize draft + link to booking.
            var patch = new Dictionary<string, object>
            {
                [InvoiceFields.IsDraft] = false,
                [InvoiceFields.Date] = receiptDate.Value.ToString(ReceiptDateFormat, CultureInfo.InvariantCulture),
                [InvoiceFields.RelatedBookings] = new[]
                {
                    $"{config.GetVersionedBaseUrl()}/booking/{bookingId}"
                }
            };
            var finalized = await client.UpdateInvoiceAsync(createdInvoice.Id, patch, ct);

            return ToolJson.Serialize(finalized);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format($"Could not create receipt for booking {bookingId}.", ex);
        }
    }

    /// <summary>
    /// Deletes an invoice by its unique identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the invoice to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A confirmation message; if the API reports an error, the invoice is re-read and the
    /// response reflects whether it is gone (success with note) or not (<c>ERROR:</c>) (US-0073).
    /// </returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    [McpServerTool(Name = "delete_invoice"), Description("Delete an invoice. Only authorized users are able to perform this action!")]
    public Task<string> DeleteInvoice(long id, CancellationToken ct) =>
        VerifiedDelete.RunAsync(
            new DeleteTarget($"Invoice with ID {id}"),
            () => client.DeleteInvoiceAsync(id, ct),
            async () => VerifiedDelete.StateOf(await client.GetInvoiceAsync(id, ct), x => x.DeletedBy),
            ct);

    /// <summary>The format of the receipt date sent to the API and accepted from the caller.</summary>
    private const string ReceiptDateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The time zone of the easyVerein bookings. Booking dates arrive as midnight in Berlin
    /// (e.g. <c>2026-10-02T00:00:00+02:00</c>) and must keep that calendar day on any server.
    /// </summary>
    private static readonly TimeZoneInfo BerlinTimeZone = FindBerlinTimeZone();

    /// <summary>
    /// Converts a booking date to its calendar day in Berlin. Dates without kind are taken as is;
    /// dates read as an instant (UTC or local) are converted to Berlin time first.
    /// </summary>
    /// <param name="value">The booking date, or <c>null</c>.</param>
    /// <returns>The calendar day, or <c>null</c> if <paramref name="value"/> is <c>null</c>.</returns>
    private static DateOnly? ToBerlinCalendarDay(DateTime? value)
    {
        if (value is null)
            return null;

        var day = value.Value.Kind == DateTimeKind.Unspecified
            ? value.Value
            : TimeZoneInfo.ConvertTime(value.Value, BerlinTimeZone);
        return DateOnly.FromDateTime(day);
    }

    /// <summary>Finds the Berlin time zone by its IANA ID, falling back to the Windows ID.</summary>
    /// <returns>The Berlin time zone.</returns>
    /// <exception cref="TimeZoneNotFoundException">Neither ID is known on this system.</exception>
    private static TimeZoneInfo FindBerlinTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }
    }

    /// <summary>
    /// The prefix of every error response of the invoice tools; shared with <see cref="VerifiedDelete"/>,
    /// which builds the error responses of <c>delete_invoice</c>.
    /// </summary>
    private const string ErrorPrefix = VerifiedDelete.ErrorPrefix;

    /// <summary>The allowed <c>kind</c> values for tool descriptions; must match <see cref="InvoiceCodes.Kinds"/>.</summary>
    private const string KindValues = "balance, donation, membership, revenue, expense, cancel, credit, selfIssuedReceipt";

    /// <summary>The allowed <c>paymentInformation</c> values for tool descriptions; must match <see cref="InvoiceCodes.PaymentInformation"/>.</summary>
    private const string PaymentInformationValues = "nothing, account, debit, cash";

    /// <summary>The result of mapping <c>kind</c> and <c>paymentInformation</c> to their API codes.</summary>
    /// <param name="Kind">The kind API code, or <c>null</c> if the value was empty.</param>
    /// <param name="PaymentInformation">The payment information API code, or <c>null</c> if the value was empty.</param>
    /// <param name="Error">An <c>ERROR:</c> message naming every invalid parameter, or <c>null</c> if both values are valid or empty.</param>
    private sealed record InvoiceCodeResult(string? Kind, string? PaymentInformation, string? Error);

    /// <summary>
    /// Maps <paramref name="kind"/> and <paramref name="paymentInformation"/> to their API codes (any casing,
    /// surrounding whitespace ignored). Empty values (see <see cref="IsBlank"/>) become <c>null</c>.
    /// </summary>
    /// <param name="kind">The invoice kind as given by the caller.</param>
    /// <param name="paymentInformation">The payment information as given by the caller.</param>
    /// <returns>The API codes, or an error naming every invalid parameter with its allowed values.</returns>
    private static InvoiceCodeResult NormalizeCodes(string? kind, string? paymentInformation)
    {
        var (kindCode, kindError) = NormalizeCode(kind, InvoiceFields.Kind, InvoiceCodes.NormalizeKind, InvoiceCodes.Kinds);
        var (paymentCode, paymentError) = NormalizeCode(
            paymentInformation, InvoiceFields.PaymentInformation,
            InvoiceCodes.NormalizePaymentInformation, InvoiceCodes.PaymentInformation);

        var errors = new[] { kindError, paymentError }.OfType<string>().ToList();
        return errors.Count == 0
            ? new InvoiceCodeResult(kindCode, paymentCode, null)
            : new InvoiceCodeResult(null, null, ErrorPrefix + string.Join("\n", errors));
    }

    /// <summary>Maps a single value to its API code.</summary>
    /// <param name="value">The caller value.</param>
    /// <param name="parameter">The parameter name used in the error message.</param>
    /// <param name="normalize">The function that maps a non-empty value to its API code, or <c>null</c> if unknown.</param>
    /// <param name="allowed">The allowed API codes, listed in the error message.</param>
    /// <returns>
    /// (<c>null</c>, <c>null</c>) if the value is empty; (code, <c>null</c>) if it is valid;
    /// (<c>null</c>, error line) if it is invalid.
    /// </returns>
    private static (string? Code, string? Error) NormalizeCode(
        string? value, string parameter, Func<string, string?> normalize, IReadOnlyList<string> allowed)
    {
        Debug.Assert(allowed.Count > 0, "allowed must contain at least one code");
        if (IsBlank(value))
            return (null, null);

        var code = normalize(value!);
        return code is not null
            ? (code, null)
            : (null, $"Invalid value '{value}' for parameter '{parameter}'. Allowed values: {string.Join(", ", allowed)}.");
    }

    /// <summary>Checks whether a string parameter is null, empty, whitespace only, or the literal "null".</summary>
    /// <param name="value">The string value to test.</param>
    /// <returns><c>true</c> if the value counts as missing; otherwise <c>false</c>.</returns>
    private static bool IsBlank(string? value) => !HasValue(value) || string.IsNullOrWhiteSpace(value);

    /// <summary>Checks whether a string parameter has a real value (not null, empty, or the literal "null").</summary>
    /// <param name="value">The string value to test.</param>
    /// <returns><c>true</c> if the value is a non-empty string different from "null"; otherwise <c>false</c>.</returns>
    private static bool HasValue(string? value) =>
        !string.IsNullOrEmpty(value) && !value.Equals("null", StringComparison.OrdinalIgnoreCase);
}
