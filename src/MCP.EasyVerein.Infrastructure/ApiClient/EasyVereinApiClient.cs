using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Domain.ValueObjects;

namespace MCP.EasyVerein.Infrastructure.ApiClient;

/// <summary>
/// HTTP client for the easyVerein REST API (FR-002 to FR-007, NFR-001, NFR-002).
/// </summary>
public class EasyVereinApiClient : IEasyVereinApiClient
{
    /// <summary>The easyVerein configuration containing API key, base URL, and version.</summary>
    private readonly EasyVereinConfiguration _config;

    /// <summary>The HTTP client used for all API requests.</summary>
    private readonly HttpClient _httpClient;

    /// <summary>The JSON serializer options used for request and response serialization.</summary>
    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="EasyVereinApiClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client used for API requests.</param>
    /// <param name="config">The easyVerein configuration containing API key and base URL.</param>
    public EasyVereinApiClient(HttpClient httpClient, EasyVereinConfiguration config)
    {
        _httpClient = httpClient;
        _config = config;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        // Authentifizierung (FR-002)
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {NormalizeApiKey(config.ApiKey)}");
    }

    /// <summary>
    /// Removes surrounding whitespace and a leading "Bearer" prefix (any casing, followed by whitespace
    /// or standing alone) from the configured API key, so that the client never sends "Bearer Bearer …" (US-0068).
    /// A key that merely starts with "Bearer" without whitespace (e.g. "Bearerxyz") is left unchanged.
    /// </summary>
    /// <param name="apiKey">The configured API key, possibly with prefix.</param>
    /// <returns>The key without prefix and surrounding whitespace; an empty string if nothing remains.</returns>
    public static string NormalizeApiKey(string? apiKey)
    {
        const string prefix = "Bearer";
        var key = (apiKey ?? string.Empty).Trim();
        if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && (key.Length == prefix.Length || char.IsWhiteSpace(key[prefix.Length])))
        {
            key = key[prefix.Length..].Trim();
        }
        return key;
    }

    /// <summary>
    /// Serializes a payload to a JSON <see cref="StringContent"/> with a fixed <c>Content-Length</c> header.
    /// Avoids <c>PostAsJsonAsync</c>/<c>ObjectContent</c>, which sends the body with
    /// <c>Transfer-Encoding: chunked</c> — easyVerein's reverse proxy rejects chunked POSTs with HTTP 411.
    /// </summary>
    /// <typeparam name="T">The payload type.</typeparam>
    /// <param name="payload">The payload to serialize.</param>
    /// <returns>A JSON <see cref="StringContent"/> with explicit length.</returns>
    private StringContent BuildJsonContent<T>(T payload)
    {
        var json = JsonSerializer.Serialize(payload, _jsonOptions);
        return new StringContent(json, System.Text.Encoding.UTF8, "application/json");
    }

    // ------------------------------------------------------------------ //
    // Accounting plan (US-0035)
    // ------------------------------------------------------------------ //

    /// <summary>Lists the accounting plans with their enabled billing accounts.</summary>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accounting plans.</returns>
    public async Task<PagedResult<AccountingPlan>> ListAccountingPlansAsync(PageRequest? paging = null, CancellationToken ct = default)
    {
        return await HandleListResponseWithPagination<AccountingPlan>(
            BuildListUrl("accounting-plan", AccountingPlanQuery.FieldQuery, paging), paging, ct);
    }

    /// <summary>Gets an accounting plan by ID.</summary>
    /// <param name="id">The accounting plan ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accounting plan, or <c>null</c> if not found.</returns>
    public async Task<AccountingPlan?> GetAccountingPlanAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"accounting-plan/{id}", AccountingPlanQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<AccountingPlan>(response, ct);
    }

    /// <summary>Updates an accounting plan with PATCH semantics.</summary>
    /// <param name="id">The accounting plan ID.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated accounting plan as returned by the API.</returns>
    public async Task<AccountingPlan> UpdateAccountingPlanAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"accounting-plan/{id}"), content, ct), ct);
        return await HandleResponse<AccountingPlan>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Announcements
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new announcement via the API.</summary>
    /// <param name="announcement">The announcement to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Announcement"/> as returned by the API.</returns>
    public async Task<Announcement> CreateAnnouncementAsync(Announcement announcement, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("announcement"), BuildJsonContent(announcement), ct), ct);
        return await HandleResponse<Announcement>(response, ct);
    }

    /// <summary>Deletes an announcement by ID.</summary>
    /// <param name="id">The unique identifier of the announcement to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteAnnouncementAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"announcement/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single announcement by ID.</summary>
    /// <param name="id">The unique identifier of the announcement.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The announcement, or <c>null</c> if not found.</returns>
    public async Task<Announcement?> GetAnnouncementAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"announcement/{id}", AnnouncementQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Announcement>(response, ct);
    }

    /// <summary>Lists announcements with optional filters.</summary>
    /// <param name="ordering">Sort order.</param>
    /// <param name="search">Search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of announcements.</returns>
    public async Task<PagedResult<Announcement>> ListAnnouncementsAsync(
        string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new AnnouncementQuery
        {
            Ordering = ordering,
            Search = search
        };
        return await HandleListResponseWithPagination<Announcement>(
            BuildListUrl("announcement", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates an announcement with PATCH semantics.</summary>
    /// <param name="id">The unique identifier of the announcement to update.</param>
    /// <param name="patchData">The patch data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Announcement"/> as returned by the API.</returns>
    public async Task<Announcement> UpdateAnnouncementAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"announcement/{id}"), content, ct), ct);
        return await HandleResponse<Announcement>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Bank Accounts
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new bank account via the API.</summary>
    /// <param name="bankAccount">The bank account to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="BankAccount"/> as returned by the API.</returns>
    public async Task<BankAccount> CreateBankAccountAsync(BankAccount bankAccount, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("bank-account"), BuildJsonContent(bankAccount), ct), ct);
        return await HandleResponse<BankAccount>(response, ct);
    }

    /// <summary>Deletes a bank account by ID.</summary>
    /// <param name="id">The bank account ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteBankAccountAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"bank-account/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single bank account by ID.</summary>
    /// <param name="id">The bank account ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The bank account, or <c>null</c> if not found.</returns>
    public async Task<BankAccount?> GetBankAccountAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"bank-account/{id}", BankAccountQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<BankAccount>(response, ct);
    }

    /// <summary>Lists bank accounts with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="iban">Optional IBAN filter (exact match).</param>
    /// <param name="bic">Optional BIC filter (exact match).</param>
    /// <param name="accountHolder">Optional account-holder filter.</param>
    /// <param name="bankName">Optional bank-name filter.</param>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching bank accounts.</returns>
    public async Task<PagedResult<BankAccount>> ListBankAccountsAsync(
        string? name = null, string? iban = null, string? bic = null,
        string? accountHolder = null, string? bankName = null,
        string? idIn = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new BankAccountQuery
        {
            Name = name,
            Iban = iban,
            Bic = bic,
            AccountHolder = accountHolder,
            BankName = bankName,
            IdIn = idIn,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<BankAccount>(
            BuildListUrl("bank-account", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a bank account with PATCH semantics.</summary>
    /// <param name="id">The bank account ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="BankAccount"/> as returned by the API.</returns>
    public async Task<BankAccount> UpdateBankAccountAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"bank-account/{id}"), content, ct), ct);
        return await HandleResponse<BankAccount>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Billing Accounts
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new billing account via the API.</summary>
    /// <param name="billingAccount">The billing account to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="BillingAccount"/> as returned by the API.</returns>
    public async Task<BillingAccount> CreateBillingAccountAsync(BillingAccount billingAccount, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("billing-account"), BuildJsonContent(billingAccount), ct), ct);
        return await HandleResponse<BillingAccount>(response, ct);
    }

    /// <summary>Deletes a billing account by ID.</summary>
    /// <param name="id">The billing account ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteBillingAccountAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"billing-account/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single billing account by ID.</summary>
    /// <param name="id">The billing account ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The billing account, or <c>null</c> if not found.</returns>
    public async Task<BillingAccount?> GetBillingAccountAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"billing-account/{id}", BillingAccountQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<BillingAccount>(response, ct);
    }

    /// <summary>Lists billing accounts with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="skr">Optional SKR chart filter.</param>
    /// <param name="skrIn">Optional comma-separated SKR charts filter.</param>
    /// <param name="numberGte">Optional number greater-or-equal filter.</param>
    /// <param name="numberLte">Optional number less-or-equal filter.</param>
    /// <param name="deleted">Optional deleted-flag filter ("true"/"false").</param>
    /// <param name="accountingPlanIsNull">Optional accountingPlan-is-null filter ("true"/"false").</param>
    /// <param name="showOwnBillingAccounts">Optional filter to show only own billing accounts ("true"/"false").</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching billing accounts.</returns>
    public async Task<PagedResult<BillingAccount>> ListBillingAccountsAsync(
        string? name = null, string? idIn = null,
        string? skr = null, string? skrIn = null,
        string? numberGte = null, string? numberLte = null,
        string? deleted = null, string? accountingPlanIsNull = null,
        string? showOwnBillingAccounts = null,
        string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new BillingAccountQuery
        {
            Name = name,
            IdIn = idIn,
            Skr = skr,
            SkrIn = skrIn,
            NumberGte = numberGte,
            NumberLte = numberLte,
            Deleted = deleted,
            AccountingPlanIsNull = accountingPlanIsNull,
            ShowOwnBillingAccounts = showOwnBillingAccounts,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<BillingAccount>(
            BuildListUrl("billing-account", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a billing account with PATCH semantics.</summary>
    /// <param name="id">The billing account ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="BillingAccount"/> as returned by the API.</returns>
    public async Task<BillingAccount> UpdateBillingAccountAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"billing-account/{id}"), content, ct), ct);
        return await HandleResponse<BillingAccount>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Booking Projects
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new booking project via the API.</summary>
    /// <param name="project">The booking project to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="BookingProject"/> as returned by the API.</returns>
    public async Task<BookingProject> CreateBookingProjectAsync(BookingProject project, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("booking-project"), BuildJsonContent(project), ct), ct);
        return await HandleResponse<BookingProject>(response, ct);
    }

    /// <summary>Deletes a booking project by ID.</summary>
    /// <param name="id">The booking project ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteBookingProjectAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"booking-project/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single booking project by ID.</summary>
    /// <param name="id">The booking project ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The booking project, or <c>null</c> if not found.</returns>
    public async Task<BookingProject?> GetBookingProjectAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"booking-project/{id}", BookingProjectQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<BookingProject>(response, ct);
    }

    /// <summary>Lists booking projects with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="short">Optional short label filter.</param>
    /// <param name="completed">Optional completed-flag filter ("true"/"false").</param>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="budgetGt">Optional budget greater-than filter.</param>
    /// <param name="budgetLt">Optional budget less-than filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching booking projects.</returns>
    public async Task<PagedResult<BookingProject>> ListBookingProjectsAsync(
        string? name = null, string? @short = null,
        string? completed = null, string? idIn = null,
        string? budgetGt = null, string? budgetLt = null,
        string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new BookingProjectQuery
        {
            Name = name,
            Short = @short,
            Completed = completed,
            IdIn = idIn,
            BudgetGt = budgetGt,
            BudgetLt = budgetLt,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<BookingProject>(
            BuildListUrl("booking-project", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a booking project with PATCH semantics.</summary>
    /// <param name="id">The booking project ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="BookingProject"/> as returned by the API.</returns>
    public async Task<BookingProject> UpdateBookingProjectAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"booking-project/{id}"), content, ct), ct);
        return await HandleResponse<BookingProject>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Invoice Items
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new invoice item via the API.</summary>
    /// <param name="item">The invoice item to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="InvoiceItem"/> as returned by the API.</returns>
    public async Task<InvoiceItem> CreateInvoiceItemAsync(InvoiceItem item, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("invoice-item"), BuildJsonContent(item), ct), ct);
        return await HandleResponse<InvoiceItem>(response, ct);
    }

    /// <summary>Deletes an invoice item by ID.</summary>
    /// <param name="id">The invoice item ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteInvoiceItemAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"invoice-item/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single invoice item by ID.</summary>
    /// <param name="id">The invoice item ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The invoice item, or <c>null</c> if not found.</returns>
    public async Task<InvoiceItem?> GetInvoiceItemAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"invoice-item/{id}", InvoiceItemQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<InvoiceItem>(response, ct);
    }

    /// <summary>Lists invoice items with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="relatedInvoice">Optional parent-invoice-ID filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching invoice items.</returns>
    public async Task<PagedResult<InvoiceItem>> ListInvoiceItemsAsync(
        string? idIn = null, string? relatedInvoice = null,
        string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new InvoiceItemQuery
        {
            IdIn = idIn,
            RelatedInvoice = relatedInvoice,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<InvoiceItem>(
            BuildListUrl("invoice-item", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates an invoice item with PATCH semantics.</summary>
    /// <param name="id">The invoice item ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="InvoiceItem"/> as returned by the API.</returns>
    public async Task<InvoiceItem> UpdateInvoiceItemAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"invoice-item/{id}"), content, ct), ct);
        return await HandleResponse<InvoiceItem>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Chairman Levels
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new chairman level via the API.</summary>
    /// <param name="level">The chairman level to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="ChairmanLevel"/> as returned by the API.</returns>
    public async Task<ChairmanLevel> CreateChairmanLevelAsync(ChairmanLevel level, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("chairman-level"), BuildJsonContent(level), ct), ct);
        return await HandleResponse<ChairmanLevel>(response, ct);
    }

    /// <summary>Deletes a chairman level by ID.</summary>
    /// <param name="id">The chairman level ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteChairmanLevelAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"chairman-level/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single chairman level by ID.</summary>
    /// <param name="id">The chairman level ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The chairman level, or <c>null</c> if not found.</returns>
    public async Task<ChairmanLevel?> GetChairmanLevelAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"chairman-level/{id}", ChairmanLevelQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<ChairmanLevel>(response, ct);
    }

    /// <summary>Lists chairman levels with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="short">Optional short label filter.</param>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching chairman levels.</returns>
    public async Task<PagedResult<ChairmanLevel>> ListChairmanLevelsAsync(
        string? name = null, string? @short = null,
        string? idIn = null, string? ordering = null,
        string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new ChairmanLevelQuery { Name = name, Short = @short, IdIn = idIn, Ordering = ordering, Search = search };

        return await HandleListResponseWithPagination<ChairmanLevel>(
            BuildListUrl("chairman-level", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a chairman level with PATCH semantics.</summary>
    /// <param name="id">The chairman level ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="ChairmanLevel"/> as returned by the API.</returns>
    public async Task<ChairmanLevel> UpdateChairmanLevelAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"chairman-level/{id}"), content, ct), ct);
        return await HandleResponse<ChairmanLevel>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Contact-Details Groups
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new contact-details group via the API.</summary>
    /// <param name="group">The contact-details group to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="ContactDetailsGroup"/> as returned by the API.</returns>
    public async Task<ContactDetailsGroup> CreateContactDetailsGroupAsync(ContactDetailsGroup group, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("contact-details-group"), BuildJsonContent(group), ct), ct);
        return await HandleResponse<ContactDetailsGroup>(response, ct);
    }

    /// <summary>Deletes a contact-details group by ID.</summary>
    /// <param name="id">The contact-details group ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteContactDetailsGroupAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"contact-details-group/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single contact-details group by ID.</summary>
    /// <param name="id">The contact-details group ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The contact-details group, or <c>null</c> if not found.</returns>
    public async Task<ContactDetailsGroup?> GetContactDetailsGroupAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"contact-details-group/{id}", ContactDetailsGroupQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<ContactDetailsGroup>(response, ct);
    }

    /// <summary>Lists contact-details groups with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="color">Optional color filter (exact match).</param>
    /// <param name="short">Optional short label filter (exact match).</param>
    /// <param name="deleted">Optional soft-delete filter.</param>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms (allowed fields: name, short).</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching contact-details groups.</returns>
    public async Task<PagedResult<ContactDetailsGroup>> ListContactDetailsGroupsAsync(
        string? name = null, string? color = null, string? @short = null,
        bool? deleted = null, string? idIn = null, string? ordering = null,
        string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new ContactDetailsGroupQuery
        {
            Name = name,
            Color = color,
            Short = @short,
            Deleted = deleted,
            IdIn = idIn,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<ContactDetailsGroup>(
            BuildListUrl("contact-details-group", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a contact-details group with PATCH semantics.</summary>
    /// <param name="id">The contact-details group ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="ContactDetailsGroup"/> as returned by the API.</returns>
    public async Task<ContactDetailsGroup> UpdateContactDetailsGroupAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"contact-details-group/{id}"), content, ct), ct);
        return await HandleResponse<ContactDetailsGroup>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Contact-Details Logs
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new contact-details log via the API.</summary>
    /// <param name="log">The contact-details log to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="ContactDetailsLog"/> as returned by the API.</returns>
    public async Task<ContactDetailsLog> CreateContactDetailsLogAsync(ContactDetailsLog log, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("contact-details-log"), BuildJsonContent(log), ct), ct);
        return await HandleResponse<ContactDetailsLog>(response, ct);
    }

    /// <summary>Deletes a contact-details log by ID.</summary>
    /// <param name="id">The contact-details log ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteContactDetailsLogAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"contact-details-log/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single contact-details log by ID.</summary>
    /// <param name="id">The contact-details log ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The contact-details log, or <c>null</c> if not found.</returns>
    public async Task<ContactDetailsLog?> GetContactDetailsLogAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"contact-details-log/{id}", ContactDetailsLogQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<ContactDetailsLog>(response, ct);
    }

    /// <summary>Lists contact-details logs with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="date">Optional exact-date filter.</param>
    /// <param name="dateGte">Optional date greater-or-equal filter.</param>
    /// <param name="dateLte">Optional date less-or-equal filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching contact-details logs.</returns>
    public async Task<PagedResult<ContactDetailsLog>> ListContactDetailsLogsAsync(
        string? idIn = null, string? date = null, string? dateGte = null,
        string? dateLte = null, string? ordering = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new ContactDetailsLogQuery
        {
            IdIn = idIn,
            Date = date,
            DateGte = dateGte,
            DateLte = dateLte,
            Ordering = ordering
        };

        return await HandleListResponseWithPagination<ContactDetailsLog>(
            BuildListUrl("contact-details-log", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a contact-details log with PATCH semantics.</summary>
    /// <param name="id">The contact-details log ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="ContactDetailsLog"/> as returned by the API.</returns>
    public async Task<ContactDetailsLog> UpdateContactDetailsLogAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"contact-details-log/{id}"), content, ct), ct);
        return await HandleResponse<ContactDetailsLog>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Custom Fields
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new custom field via the API.</summary>
    /// <param name="field">The custom field to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="CustomField"/> as returned by the API.</returns>
    public async Task<CustomField> CreateCustomFieldAsync(CustomField field, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("custom-field"), BuildJsonContent(field), ct), ct);
        return await HandleResponse<CustomField>(response, ct);
    }

    /// <summary>Deletes a custom field by ID.</summary>
    /// <param name="id">The custom-field ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteCustomFieldAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"custom-field/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single custom field by ID.</summary>
    /// <param name="id">The custom-field ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The custom field, or <c>null</c> if not found.</returns>
    public async Task<CustomField?> GetCustomFieldAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"custom-field/{id}", CustomFieldQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<CustomField>(response, ct);
    }

    /// <summary>Lists custom fields with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="color">Optional color filter (exact match).</param>
    /// <param name="kind">Optional kind-code filter.</param>
    /// <param name="settingsType">Optional field-type filter.</param>
    /// <param name="settingsTypeIn">Optional comma-separated list of field types filter.</param>
    /// <param name="memberEdit">Optional editable-in-member-area filter.</param>
    /// <param name="memberShow">Optional show-in-member-area filter.</param>
    /// <param name="deleted">Optional soft-delete filter.</param>
    /// <param name="collection">Optional collection (tab/group) ID filter.</param>
    /// <param name="collectionIsnull">Optional no-collection filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms (allowed fields: name, color, short).</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching custom fields.</returns>
    public async Task<PagedResult<CustomField>> ListCustomFieldsAsync(
        string? idIn = null, string? name = null, string? color = null, string? kind = null,
        string? settingsType = null, string? settingsTypeIn = null, bool? memberEdit = null,
        bool? memberShow = null, bool? deleted = null, string? collection = null,
        bool? collectionIsnull = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new CustomFieldQuery
        {
            IdIn = idIn,
            Name = name,
            Color = color,
            Kind = kind,
            SettingsType = settingsType,
            SettingsTypeIn = settingsTypeIn,
            MemberEdit = memberEdit,
            MemberShow = memberShow,
            Deleted = deleted,
            Collection = collection,
            CollectionIsnull = collectionIsnull,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<CustomField>(
            BuildListUrl("custom-field", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a custom field with PATCH semantics.</summary>
    /// <param name="id">The custom-field ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomField"/> as returned by the API.</returns>
    public async Task<CustomField> UpdateCustomFieldAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"custom-field/{id}"), content, ct), ct);
        return await HandleResponse<CustomField>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Custom Field Collections
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new custom field collection via the API.</summary>
    /// <param name="collection">The custom field collection to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="CustomFieldCollection"/> as returned by the API.</returns>
    public async Task<CustomFieldCollection> CreateCustomFieldCollectionAsync(CustomFieldCollection collection, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("custom-field-collection"), BuildJsonContent(collection), ct), ct);
        return await HandleResponse<CustomFieldCollection>(response, ct);
    }

    /// <summary>Deletes a custom field collection by ID.</summary>
    /// <param name="id">The custom-field-collection ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteCustomFieldCollectionAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"custom-field-collection/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single custom field collection by ID.</summary>
    /// <param name="id">The custom-field-collection ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The custom field collection, or <c>null</c> if not found.</returns>
    public async Task<CustomFieldCollection?> GetCustomFieldCollectionAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"custom-field-collection/{id}", CustomFieldCollectionQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<CustomFieldCollection>(response, ct);
    }

    /// <summary>Lists custom field collections with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="position">Optional position filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching custom field collections.</returns>
    public async Task<PagedResult<CustomFieldCollection>> ListCustomFieldCollectionsAsync(
        string? idIn = null, int? position = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new CustomFieldCollectionQuery
        {
            IdIn = idIn,
            Position = position,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<CustomFieldCollection>(
            BuildListUrl("custom-field-collection", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a custom field collection with PATCH semantics.</summary>
    /// <param name="id">The custom-field-collection ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomFieldCollection"/> as returned by the API.</returns>
    public async Task<CustomFieldCollection> UpdateCustomFieldCollectionAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"custom-field-collection/{id}"), content, ct), ct);
        return await HandleResponse<CustomFieldCollection>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Custom Filters
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new custom filter via the API.</summary>
    /// <param name="filter">The custom filter to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="CustomFilter"/> as returned by the API.</returns>
    public async Task<CustomFilter> CreateCustomFilterAsync(CustomFilter filter, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("custom-filter"), BuildJsonContent(filter), ct), ct);
        return await HandleResponse<CustomFilter>(response, ct);
    }

    /// <summary>Deletes a custom filter by ID.</summary>
    /// <param name="id">The custom-filter ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteCustomFilterAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"custom-filter/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single custom filter by ID.</summary>
    /// <param name="id">The custom-filter ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The custom filter, or <c>null</c> if not found.</returns>
    public async Task<CustomFilter?> GetCustomFilterAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"custom-filter/{id}", CustomFilterQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<CustomFilter>(response, ct);
    }

    /// <summary>Lists custom filters with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="name">Optional name filter (exact match).</param>
    /// <param name="model">Optional filter-model filter.</param>
    /// <param name="modelIn">Optional comma-separated list of filter models.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms (allowed field: name).</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching custom filters.</returns>
    public async Task<PagedResult<CustomFilter>> ListCustomFiltersAsync(
        string? idIn = null, string? name = null, string? model = null, string? modelIn = null,
        string? ordering = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new CustomFilterQuery
        {
            IdIn = idIn,
            Name = name,
            Model = model,
            ModelIn = modelIn,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<CustomFilter>(
            BuildListUrl("custom-filter", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a custom filter with PATCH semantics.</summary>
    /// <param name="id">The custom-filter ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomFilter"/> as returned by the API.</returns>
    public async Task<CustomFilter> UpdateCustomFilterAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"custom-filter/{id}"), content, ct), ct);
        return await HandleResponse<CustomFilter>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Custom Tax Rates
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new organization-specific tax rate via the API.</summary>
    /// <param name="rate">The tax rate to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="CustomTaxRate"/> as returned by the API.</returns>
    public async Task<CustomTaxRate> CreateCustomTaxRateAsync(CustomTaxRate rate, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("custom-tax-rate"), BuildJsonContent(rate), ct), ct);
        return await HandleResponse<CustomTaxRate>(response, ct);
    }

    /// <summary>Deletes an organization-specific tax rate by ID.</summary>
    /// <param name="id">The tax-rate ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteCustomTaxRateAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"custom-tax-rate/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single tax rate by ID.</summary>
    /// <param name="id">The tax-rate ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The tax rate, or <c>null</c> if not found.</returns>
    public async Task<CustomTaxRate?> GetCustomTaxRateAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"custom-tax-rate/{id}", CustomTaxRateQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<CustomTaxRate>(response, ct);
    }

    /// <summary>Lists tax rates with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="taxName">Optional tax-rate label filter (exact match).</param>
    /// <param name="taxNameNe">Optional tax-rate label to exclude.</param>
    /// <param name="customTaxRate">Optional percentage filter.</param>
    /// <param name="customTaxRateNe">Optional percentage to exclude.</param>
    /// <param name="orgIsnull">Optional standard-rate filter.</param>
    /// <param name="deleted">Optional soft-delete filter.</param>
    /// <param name="showAllowedToUse">Optional filter returning only usable rates.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms (allowed field: taxName).</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching tax rates.</returns>
    public async Task<PagedResult<CustomTaxRate>> ListCustomTaxRatesAsync(
        string? idIn = null, string? taxName = null, string? taxNameNe = null,
        string? customTaxRate = null, string? customTaxRateNe = null, bool? orgIsnull = null,
        bool? deleted = null, bool? showAllowedToUse = null, string? ordering = null,
        string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new CustomTaxRateQuery
        {
            IdIn = idIn,
            TaxName = taxName,
            TaxNameNe = taxNameNe,
            CustomTaxRate = customTaxRate,
            CustomTaxRateNe = customTaxRateNe,
            OrgIsnull = orgIsnull,
            Deleted = deleted,
            ShowAllowedToUse = showAllowedToUse,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<CustomTaxRate>(
            BuildListUrl("custom-tax-rate", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates an organization-specific tax rate with PATCH semantics.</summary>
    /// <param name="id">The tax-rate ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomTaxRate"/> as returned by the API.</returns>
    public async Task<CustomTaxRate> UpdateCustomTaxRateAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"custom-tax-rate/{id}"), content, ct), ct);
        return await HandleResponse<CustomTaxRate>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // DOSB Sports (read-only)
    // ------------------------------------------------------------------ //

    /// <summary>Gets a single DOSB sport by ID.</summary>
    /// <param name="id">The DOSB-sport ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The DOSB sport, or <c>null</c> if not found.</returns>
    public async Task<DosbSport?> GetDosbSportAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"dosb-sport/{id}", DosbSportQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<DosbSport>(response, ct);
    }

    /// <summary>Lists DOSB sports with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="title">Optional title filter (exact match).</param>
    /// <param name="sportNumber">Optional DOSB sport number filter.</param>
    /// <param name="federationNumber">Optional federation number filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching DOSB sports.</returns>
    public async Task<PagedResult<DosbSport>> ListDosbSportsAsync(
        string? idIn = null, string? title = null, string? sportNumber = null,
        string? federationNumber = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new DosbSportQuery
        {
            IdIn = idIn,
            Title = title,
            SportNumber = sportNumber,
            FederationNumber = federationNumber,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<DosbSport>(
            BuildListUrl("dosb-sport", query.ToString(), paging), paging, ct);
    }

    // ------------------------------------------------------------------ //
    // Feature Requests (public easyVerein product idea board)
    // ------------------------------------------------------------------ //

    /// <summary>Submits a new feature request to the public idea board.</summary>
    /// <param name="request">The feature request to submit.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="FeatureRequest"/> as returned by the API.</returns>
    public async Task<FeatureRequest> CreateFeatureRequestAsync(FeatureRequest request, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("feature-request"), BuildJsonContent(request), ct), ct);
        return await HandleResponse<FeatureRequest>(response, ct);
    }

    /// <summary>Gets a single feature request by ID.</summary>
    /// <param name="id">The feature-request ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The feature request, or <c>null</c> if not found.</returns>
    public async Task<FeatureRequest?> GetFeatureRequestAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"feature-request/{id}", FeatureRequestQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<FeatureRequest>(response, ct);
    }

    /// <summary>Lists feature requests with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="status">Optional status code filter.</param>
    /// <param name="category">Optional category code filter.</param>
    /// <param name="authorIsme">Optional own-requests filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms (allowed fields: title, description).</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching feature requests.</returns>
    public async Task<PagedResult<FeatureRequest>> ListFeatureRequestsAsync(
        string? idIn = null, string? status = null, string? category = null, bool? authorIsme = null,
        string? ordering = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new FeatureRequestQuery
        {
            IdIn = idIn,
            Status = status,
            Category = category,
            AuthorIsme = authorIsme,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<FeatureRequest>(
            BuildListUrl("feature-request", query.ToString(), paging), paging, ct);
    }

    /// <summary>
    /// Casts a vote for or against a feature request. The API models the vote as a GET request
    /// on <c>feature-request/{id}/voteFor</c> or <c>feature-request/{id}/voteAgainst</c>.
    /// </summary>
    /// <param name="id">The feature-request ID.</param>
    /// <param name="inFavor"><c>true</c> to vote in favor, <c>false</c> to vote against.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The raw response body of the API.</returns>
    public async Task<string> VoteFeatureRequestAsync(long id, bool inFavor, CancellationToken ct = default)
    {
        var action = inFavor ? FeatureRequestFields.VoteForAction : FeatureRequestFields.VoteAgainstAction;
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildUrl($"feature-request/{id}/{action}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    // ------------------------------------------------------------------ //
    // Forums
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new forum via the API.</summary>
    /// <param name="forum">The forum to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Forum"/> as returned by the API.</returns>
    public async Task<Forum> CreateForumAsync(Forum forum, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("forum"), BuildJsonContent(forum), ct), ct);
        return await HandleResponse<Forum>(response, ct);
    }

    /// <summary>Deletes a forum by ID.</summary>
    /// <param name="id">The forum ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteForumAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"forum/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single forum by ID.</summary>
    /// <param name="id">The forum ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The forum, or <c>null</c> if not found.</returns>
    public async Task<Forum?> GetForumAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"forum/{id}", ForumQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Forum>(response, ct);
    }

    /// <summary>Lists forums with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="name">Optional forum name filter (exact match).</param>
    /// <param name="nameNot">Optional forum name to exclude.</param>
    /// <param name="slug">Optional slug filter (exact match).</param>
    /// <param name="slugNot">Optional slug to exclude.</param>
    /// <param name="type">Optional forum kind filter.</param>
    /// <param name="createdGt">Optional filter: created after this date.</param>
    /// <param name="createdLt">Optional filter: created before this date.</param>
    /// <param name="updatedGt">Optional filter: updated after this date.</param>
    /// <param name="updatedLt">Optional filter: updated before this date.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching forums.</returns>
    public async Task<PagedResult<Forum>> ListForumsAsync(
        string? idIn = null, string? name = null, string? nameNot = null,
        string? slug = null, string? slugNot = null, int? type = null,
        string? createdGt = null, string? createdLt = null,
        string? updatedGt = null, string? updatedLt = null,
        string? ordering = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new ForumQuery
        {
            IdIn = idIn,
            Name = name,
            NameNot = nameNot,
            Slug = slug,
            SlugNot = slugNot,
            Type = type,
            CreatedGt = createdGt,
            CreatedLt = createdLt,
            UpdatedGt = updatedGt,
            UpdatedLt = updatedLt,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<Forum>(
            BuildListUrl("forum", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a forum with PATCH semantics.</summary>
    /// <param name="id">The forum ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Forum"/> as returned by the API.</returns>
    public async Task<Forum> UpdateForumAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"forum/{id}"), content, ct), ct);
        return await HandleResponse<Forum>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Get Token (login with user credentials)
    // ------------------------------------------------------------------ //

    /// <summary>Logs in with user credentials and obtains an API token.</summary>
    /// <param name="username">The login name, built as <c>$orgShort_$emailOrUsername</c>.</param>
    /// <param name="password">The user's password.</param>
    /// <param name="twoFactorCode">Optional two-factor code (only for users with 2FA enabled).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The issued token or a two-factor challenge.</returns>
    public async Task<GetTokenResult> GetTokenAsync(
        string username, string password, string? twoFactorCode = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, string>
        {
            [GetTokenFields.Username] = username,
            [GetTokenFields.Password] = password
        };
        if (!string.IsNullOrEmpty(twoFactorCode))
            body[GetTokenFields.TwoFactor] = twoFactorCode;

        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("get-token"), BuildJsonContent(body), ct), ct);
        return await HandleResponse<GetTokenResult>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Inventory Objects
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new inventory object via the API.</summary>
    /// <param name="inventoryObject">The inventory object to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="InventoryObject"/> as returned by the API.</returns>
    public async Task<InventoryObject> CreateInventoryObjectAsync(
        InventoryObject inventoryObject, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("inventory-object"), BuildJsonContent(inventoryObject), ct), ct);
        return await HandleResponse<InventoryObject>(response, ct);
    }

    /// <summary>Deletes an inventory object by ID (moves it to the wastebasket).</summary>
    /// <param name="id">The inventory object ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteInventoryObjectAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"inventory-object/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single inventory object by ID.</summary>
    /// <param name="id">The inventory object ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The inventory object, or <c>null</c> if not found.</returns>
    public async Task<InventoryObject?> GetInventoryObjectAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"inventory-object/{id}", InventoryObjectQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<InventoryObject>(response, ct);
    }

    /// <summary>Lists inventory objects with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="name">Optional object name filter.</param>
    /// <param name="identifier">Optional article number filter.</param>
    /// <param name="lendingAvailable">Optional filter for objects that can be lent.</param>
    /// <param name="deleted">Optional soft-deleted filter.</param>
    /// <param name="locationObject">Optional location ID filter.</param>
    /// <param name="locationObjectNot">Optional location ID to exclude.</param>
    /// <param name="inventoryObjectGroups">Optional comma-separated list of group IDs filter.</param>
    /// <param name="inventoryObjectGroupsNot">Optional comma-separated list of group IDs to exclude.</param>
    /// <param name="lendingState">Optional lending state filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching inventory objects.</returns>
    public async Task<PagedResult<InventoryObject>> ListInventoryObjectsAsync(
        string? idIn = null, string? name = null, string? identifier = null,
        bool? lendingAvailable = null, bool? deleted = null,
        long? locationObject = null, long? locationObjectNot = null,
        string? inventoryObjectGroups = null, string? inventoryObjectGroupsNot = null,
        string? lendingState = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new InventoryObjectQuery
        {
            IdIn = idIn,
            Name = name,
            Identifier = identifier,
            LendingAvailable = lendingAvailable,
            Deleted = deleted,
            LocationObject = locationObject,
            LocationObjectNot = locationObjectNot,
            InventoryObjectGroups = inventoryObjectGroups,
            InventoryObjectGroupsNot = inventoryObjectGroupsNot,
            LendingState = lendingState,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<InventoryObject>(
            BuildListUrl("inventory-object", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates an inventory object with PATCH semantics.</summary>
    /// <param name="id">The inventory object ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="InventoryObject"/> as returned by the API.</returns>
    public async Task<InventoryObject> UpdateInventoryObjectAsync(
        long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"inventory-object/{id}"), content, ct), ct);
        return await HandleResponse<InventoryObject>(response, ct);
    }

    // ------------------------------------------------------------------ //
    // Inventory Object Groups
    // ------------------------------------------------------------------ //

    /// <summary>Creates a new inventory object group via the API.</summary>
    /// <param name="group">The group to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="InventoryObjectGroup"/> as returned by the API.</returns>
    public async Task<InventoryObjectGroup> CreateInventoryObjectGroupAsync(
        InventoryObjectGroup group, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("inventory-object-group"), BuildJsonContent(group), ct), ct);
        return await HandleResponse<InventoryObjectGroup>(response, ct);
    }

    /// <summary>Deletes an inventory object group by ID (moves it to the wastebasket).</summary>
    /// <param name="id">The group ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteInventoryObjectGroupAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"inventory-object-group/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single inventory object group by ID.</summary>
    /// <param name="id">The group ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The group, or <c>null</c> if not found.</returns>
    public async Task<InventoryObjectGroup?> GetInventoryObjectGroupAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(
                BuildGetUrl($"inventory-object-group/{id}", InventoryObjectGroupQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<InventoryObjectGroup>(response, ct);
    }

    /// <summary>Lists inventory object groups with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="name">Optional group name filter.</param>
    /// <param name="color">Optional hex color filter.</param>
    /// <param name="short">Optional short-label filter.</param>
    /// <param name="deleted">Optional soft-deleted filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching groups.</returns>
    public async Task<PagedResult<InventoryObjectGroup>> ListInventoryObjectGroupsAsync(
        string? idIn = null, string? name = null, string? color = null, string? @short = null,
        bool? deleted = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new InventoryObjectGroupQuery
        {
            IdIn = idIn,
            Name = name,
            Color = color,
            Short = @short,
            Deleted = deleted,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<InventoryObjectGroup>(
            BuildListUrl("inventory-object-group", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates an inventory object group with PATCH semantics.</summary>
    /// <param name="id">The group ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="InventoryObjectGroup"/> as returned by the API.</returns>
    public async Task<InventoryObjectGroup> UpdateInventoryObjectGroupAsync(
        long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"inventory-object-group/{id}"), content, ct), ct);
        return await HandleResponse<InventoryObjectGroup>(response, ct);
    }

    /// <summary>Creates a new lending via the API.</summary>
    /// <param name="lending">The lending to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Lending"/> as returned by the API.</returns>
    public async Task<Lending> CreateLendingAsync(Lending lending, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("lending"), BuildJsonContent(lending), ct), ct);
        return await HandleResponse<Lending>(response, ct);
    }

    /// <summary>Deletes a lending by its unique identifier (moves it to the wastebasket).</summary>
    /// <param name="id">The lending ID to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteLendingAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"lending/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Gets a single lending by its unique identifier.</summary>
    /// <param name="id">The lending ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Lending"/>, or <c>null</c> if the API returns 404.</returns>
    public async Task<Lending?> GetLendingAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"lending/{id}", LendingQuery.FieldQuery), ct), ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        return await HandleResponse<Lending>(response, ct);
    }

    /// <summary>Lists the organization's lendings with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of IDs filter.</param>
    /// <param name="parentInventoryObject">Optional inventory object filter.</param>
    /// <param name="parentInventoryObjectNot">Optional inventory object to exclude.</param>
    /// <param name="borrowMember">Optional borrowing member filter.</param>
    /// <param name="borrowMemberNot">Optional borrowing member to exclude.</param>
    /// <param name="borrowAddress">Optional borrower contact details filter.</param>
    /// <param name="borrowAddressNot">Optional borrower contact details to exclude.</param>
    /// <param name="state">Optional lending state filter.</param>
    /// <param name="stateNot">Optional lending state to exclude.</param>
    /// <param name="borrowingDate">Optional exact borrowing date filter.</param>
    /// <param name="borrowingDateGte">Optional minimum borrowing date filter.</param>
    /// <param name="borrowingDateLte">Optional maximum borrowing date filter.</param>
    /// <param name="returnDate">Optional exact return date filter.</param>
    /// <param name="returnDateGte">Optional minimum return date filter.</param>
    /// <param name="returnDateLte">Optional maximum return date filter.</param>
    /// <param name="quantity">Optional exact quantity filter.</param>
    /// <param name="quantityGt">Optional minimum quantity filter (exclusive).</param>
    /// <param name="quantityLt">Optional maximum quantity filter (exclusive).</param>
    /// <param name="futureReturnDate">Optional filter limiting the result to lendings returned in the future.</param>
    /// <param name="deleted">Optional soft-deleted filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching lendings.</returns>
    public async Task<PagedResult<Lending>> ListLendingsAsync(
        string? idIn = null, long? parentInventoryObject = null, long? parentInventoryObjectNot = null,
        long? borrowMember = null, long? borrowMemberNot = null,
        long? borrowAddress = null, long? borrowAddressNot = null,
        string? state = null, string? stateNot = null,
        string? borrowingDate = null, string? borrowingDateGte = null, string? borrowingDateLte = null,
        string? returnDate = null, string? returnDateGte = null, string? returnDateLte = null,
        int? quantity = null, int? quantityGt = null, int? quantityLt = null,
        bool? futureReturnDate = null, bool? deleted = null,
        string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new LendingQuery
        {
            IdIn = idIn,
            ParentInventoryObject = parentInventoryObject,
            ParentInventoryObjectNot = parentInventoryObjectNot,
            BorrowMember = borrowMember,
            BorrowMemberNot = borrowMemberNot,
            BorrowAddress = borrowAddress,
            BorrowAddressNot = borrowAddressNot,
            State = state,
            StateNot = stateNot,
            BorrowingDate = borrowingDate,
            BorrowingDateGte = borrowingDateGte,
            BorrowingDateLte = borrowingDateLte,
            ReturnDate = returnDate,
            ReturnDateGte = returnDateGte,
            ReturnDateLte = returnDateLte,
            Quantity = quantity,
            QuantityGt = quantityGt,
            QuantityLt = quantityLt,
            FutureReturnDate = futureReturnDate,
            Deleted = deleted,
            Ordering = ordering,
            Search = search
        };

        return await HandleListResponseWithPagination<Lending>(
            BuildListUrl("lending", query.ToString(), paging), paging, ct);
    }

    /// <summary>Updates a lending with PATCH semantics.</summary>
    /// <param name="id">The lending ID to update.</param>
    /// <param name="patchData">An object containing the fields to patch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Lending"/> as returned by the API.</returns>
    public async Task<Lending> UpdateLendingAsync(
        long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"lending/{id}"), content, ct), ct);
        return await HandleResponse<Lending>(response, ct);
    }

    /// <summary>Creates a new booking via the API.</summary>
    /// <param name="booking">The booking to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Booking"/> as returned by the API.</returns>
    public async Task<Booking> CreateBookingAsync(Booking booking, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("booking"), BuildJsonContent(booking), ct), ct);
        return await HandleResponse<Booking>(response, ct);
    }

    /// <summary>Creates a new calendar via the API.</summary>
    /// <param name="calendar">The calendar to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Calendar"/> as returned by the API.</returns>
    public async Task<Calendar> CreateCalendarAsync(Calendar calendar, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("calendar"), BuildJsonContent(calendar), ct), ct);
        return await HandleResponse<Calendar>(response, ct);
    }

    /// <summary>
    /// Creates a new contact details record via the API.
    /// </summary>
    /// <param name="contact">The contact details to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="ContactDetails"/> as returned by the API.</returns>
    public async Task<ContactDetails> CreateContactDetailsAsync(
        ContactDetails contact, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("contact-details"), BuildJsonContent(contact), ct), ct);
        return await HandleResponse<ContactDetails>(response, ct);
    }

    /// <summary>
    /// Creates a new event via the API.
    /// </summary>
    /// <param name="ev">The event to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Event"/> as returned by the API.</returns>
    public async Task<Event> CreateEventAsync(Event ev, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("event"), BuildJsonContent(ev), ct), ct);
        return await HandleResponse<Event>(response, ct);
    }

    /// <summary>
    /// Creates a new invoice via the API.
    /// </summary>
    /// <param name="invoice">The invoice to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Invoice"/> as returned by the API.</returns>
    public async Task<Invoice> CreateInvoiceAsync(Invoice invoice, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("invoice"), BuildJsonContent(invoice), ct), ct);
        return await HandleResponse<Invoice>(response, ct);
    }

    /// <summary>
    /// Creates a new member by first creating contact details and then the member record.
    /// </summary>
    /// <param name="emailOrUserName">The email address or username for the new member.</param>
    /// <param name="contactDetails">The contact details to associate with the member.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="Member"/> as returned by the API.</returns>
    public async Task<Member> CreateMemberAsync(
        string emailOrUserName, ContactDetails contactDetails, CancellationToken ct = default)
    {
        var createdContact = await CreateContactDetailsAsync(contactDetails, ct);
        var payload = new { emailOrUserName, contactDetails = createdContact.Id };
        var response = await SendWithErrorHandling(
            () => _httpClient.PostAsync(BuildUrl("member"), BuildJsonContent(payload), ct), ct);
        return await HandleResponse<Member>(response, ct);
    }

    /// <summary>Deletes a booking by its identifier.</summary>
    /// <param name="id">The unique identifier of the booking to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteBookingAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"booking/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Deletes a calendar by its identifier.</summary>
    /// <param name="id">The unique identifier of the calendar to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteCalendarAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"calendar/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>
    /// Deletes a contact details record by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the contact details to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteContactDetailsAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"contact-details/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>
    /// Deletes an event by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the event to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteEventAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"event/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>
    /// Deletes an invoice by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the invoice to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteInvoiceAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"invoice/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>
    /// Deletes a member by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the member to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task DeleteMemberAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.DeleteAsync(BuildUrl($"member/{id}"), ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
    }

    /// <summary>Retrieves a single booking by its identifier.</summary>
    /// <param name="id">The unique identifier of the booking.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Booking"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Booking?> GetBookingAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"booking/{id}", BookingQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Booking>(response, ct);
    }

    /// <summary>Retrieves a single calendar by its identifier.</summary>
    /// <param name="id">The unique identifier of the calendar.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Calendar"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Calendar?> GetCalendarAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"calendar/{id}", CalendarQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Calendar>(response, ct);
    }

    /// <summary>
    /// Retrieves a single contact details record by its identifier (FR-007).
    /// </summary>
    /// <param name="id">The unique identifier of the contact details.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="ContactDetails"/> if found; otherwise <c>null</c>.</returns>
    public async Task<ContactDetails?> GetContactDetailsAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"contact-details/{id}", ContactDetailsQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        return await HandleResponse<ContactDetails>(response, ct);
    }

    /// <summary>
    /// Retrieves a single event by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the event.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Event"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Event?> GetEventAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"event/{id}", EventQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Event>(response, ct);
    }

    /// <summary>Lists events with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter.</param>
    /// <param name="startGte">Optional start date greater than or equal filter.</param>
    /// <param name="startLte">Optional start date less than or equal filter.</param>
    /// <param name="endGte">Optional end date greater than or equal filter.</param>
    /// <param name="endLte">Optional end date less than or equal filter.</param>
    /// <param name="calendar">Optional calendar ID filter.</param>
    /// <param name="canceled">Optional canceled filter.</param>
    /// <param name="isPublic">Optional public visibility filter.</param>
    /// <param name="idIn">Optional comma-separated IDs filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="Event"/> records.</returns>
    public async Task<PagedResult<Event>> ListEventsAsync(string? name = null, string? startGte = null,
        string? startLte = null, string? endGte = null, string? endLte = null,
        string? calendar = null, string? canceled = null, string? isPublic = null,
        string? idIn = null, string? ordering = null, string[]? search = null,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new EventQuery
        {
            Name = name,
            StartGte = startGte,
            StartLte = startLte,
            EndGte = endGte,
            EndLte = endLte,
            Calendar = calendar,
            Canceled = canceled,
            IsPublic = isPublic,
            IdIn = idIn,
            Ordering = ordering,
            Search = search
        };
        return await HandleListResponseWithPagination<Event>(BuildListUrl("event", query.ToString(), paging), paging, ct);
    }

    /// <summary>
    /// Retrieves a single invoice by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the invoice.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Invoice"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Invoice?> GetInvoiceAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"invoice/{id}", InvoiceQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await HandleResponse<Invoice>(response, ct);
    }

    /// <summary>
    /// Retrieves all invoices with automatic pagination.
    /// </summary>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of all <see cref="Invoice"/> records.</returns>
    public async Task<PagedResult<Invoice>> GetInvoicesAsync(PageRequest? paging = null, CancellationToken ct = default)
    {
        return await HandleListResponseWithPagination<Invoice>(
            BuildListUrl("invoice", InvoiceQuery.FieldQuery, paging), paging, ct);
    }

    /// <summary>
    /// Retrieves a single member by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the member.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The <see cref="Member"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Member?> GetMemberAsync(long id, CancellationToken ct = default)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(BuildGetUrl($"member/{id}", MemberQuery.FieldQuery), ct), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        return await HandleResponse<Member>(response, ct);
    }

    /// <summary>Lists bookings with optional filters and automatic pagination.</summary>
    /// <param name="idIn">Optional comma-separated list of booking IDs (maps to API filter '<c>id__in</c>').</param>
    /// <param name="date">Optional exact date filter.</param>
    /// <param name="dateGt">Optional filter for dates greater than the specified value.</param>
    /// <param name="dateLt">Optional filter for dates less than the specified value.</param>
    /// <param name="ordering">Optional ordering criterion for the results.</param>
    /// <param name="search">Optional search terms to filter bookings.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="Booking"/> records.</returns>
    public async Task<PagedResult<Booking>> ListBookingsAsync(string? idIn = null, string? date = default, string? dateGt = default, string? dateLt = default, string? ordering = default, string[]? search = default,
        PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new BookingQuery
        {
            IdIn = idIn,
            Search = search,
            Date = date,
            DateGt = dateGt,
            DateLt = dateLt,
            Ordering = ordering
        };
        return await HandleListResponseWithPagination<Booking>(
            BuildListUrl("booking", query.ToString(), paging), paging, ct);
    }

    /// <summary>Lists calendars with optional filters and automatic pagination.</summary>
    /// <param name="name">Optional name filter.</param>
    /// <param name="color">Optional color filter.</param>
    /// <param name="short_">Optional short name filter.</param>
    /// <param name="nameNot">Optional name negation filter.</param>
    /// <param name="colorNot">Optional color negation filter.</param>
    /// <param name="shortNot">Optional short name negation filter.</param>
    /// <param name="idIn">Optional comma-separated IDs filter.</param>
    /// <param name="allowedGroups">Optional allowed groups filter.</param>
    /// <param name="ordering">Optional ordering criterion.</param>
    /// <param name="search">Optional search terms.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="Calendar"/> records.</returns>
    public async Task<PagedResult<Calendar>> ListCalendarsAsync(string? name = null, string? color = null,
        string? short_ = null, string? nameNot = null, string? colorNot = null,
        string? shortNot = null, string? idIn = null, string? allowedGroups = null,
        string? ordering = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new CalendarQuery
        {
            Name = name,
            Color = color,
            Short = short_,
            NameNot = nameNot,
            ColorNot = colorNot,
            ShortNot = shortNot,
            IdIn = idIn,
            AllowedGroups = allowedGroups,
            Ordering = ordering,
            Search = search
        };
        return await HandleListResponseWithPagination<Calendar>(BuildListUrl("calendar", query.ToString(), paging), paging, ct);
    }

    /// <summary>
    /// Lists contact details with optional filters and automatic pagination.
    /// </summary>
    /// <param name="id">Optional filter by contact details identifier.</param>
    /// <param name="firstName">Optional filter by first name.</param>
    /// <param name="familyName">Optional filter by family name.</param>
    /// <param name="search">Optional search terms; all terms must match (AND), each in any of the searchable fields.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="ContactDetails"/> records.</returns>
    public async Task<PagedResult<ContactDetails>> ListContactDetailsAsync(long? id = null, string? firstName = null,
        string? familyName = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new ContactDetailsQuery
        {
            Id = id,
            FirstName = firstName,
            FamilyName = familyName,
            Search = search
        };
        return await HandleListResponseWithPagination<ContactDetails>(
            BuildListUrl("contact-details", query.ToString(), paging), paging, ct);
    }

    /// <summary>
    /// Lists members with optional filters and automatic pagination.
    /// </summary>
    /// <param name="id">Optional filter by member identifier.</param>
    /// <param name="membershipNumber">Optional filter by membership number.</param>
    /// <param name="search">Optional search terms to filter members.</param>
    /// <param name="paging">Optional page to fetch; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="Member"/> records.</returns>
    public async Task<PagedResult<Member>> ListMembersAsync(long? id = null, string? membershipNumber = null, string[]? search = null, PageRequest? paging = null, CancellationToken ct = default)
    {
        var query = new MemberQuery
        {
            Id = id,
            MembershipNumber = membershipNumber,
            Search = search
        };
        return await HandleListResponseWithPagination<Member>(
            BuildListUrl("member", query.ToString(), paging), paging, ct);
    }

    // --- Bookings (FR-045) ---
    /// <summary>Partially updates a booking with a patch dictionary.</summary>
    /// <param name="id">The unique identifier of the booking to update.</param>
    /// <param name="patchData">An object containing only the fields to update.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Booking"/> as returned by the API.</returns>
    public async Task<Booking> UpdateBookingAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"booking/{id}"), content, ct), ct);
        return await HandleResponse<Booking>(response, ct);
    }

    /// <summary>Partially updates a calendar with a patch dictionary.</summary>
    /// <param name="id">The unique identifier of the calendar to update.</param>
    /// <param name="patchData">An object containing only the fields to update.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Calendar"/> as returned by the API.</returns>
    public async Task<Calendar> UpdateCalendarAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"calendar/{id}"), content, ct), ct);
        return await HandleResponse<Calendar>(response, ct);
    }

    /// <summary>
    /// Updates an existing contact details record with a partial patch.
    /// </summary>
    /// <param name="id">The unique identifier of the contact details to update.</param>
    /// <param name="patchData">An object containing only the fields to update.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="ContactDetails"/> as returned by the API.</returns>
    public async Task<ContactDetails> UpdateContactDetailsAsync(
        long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"contact-details/{id}"), content, ct), ct);
        return await HandleResponse<ContactDetails>(response, ct);
    }

    /// <summary>
    /// Updates an existing event (FR-006).
    /// </summary>
    /// <param name="id">The unique identifier of the event to update.</param>
    /// <param name="patchData">The patch data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Event" /> as returned by the API.</returns>
    public async Task<string> UpdateEventAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"event/{id}"), content, ct), ct);
        await EnsureSuccessOrThrowAsync(response, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// <summary>
    /// Updates an existing invoice (FR-005).
    /// </summary>
    /// <param name="id">The unique identifier of the invoice to update.</param>
    /// <param name="patchData">The patch data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Invoice" /> as returned by the API.</returns>
    public async Task<Invoice> UpdateInvoiceAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"invoice/{id}"), content, ct), ct);
        return await HandleResponse<Invoice>(response, ct);
    }

    /// <summary>
    /// Updates an existing member (FR-003, FR-004).
    /// </summary>
    /// <param name="id">The unique identifier of the member to update.</param>
    /// <param name="patchData">The patch data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="Member" /> as returned by the API.</returns>
    public async Task<Member> UpdateMemberAsync(long id, object patchData, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(patchData, patchData.GetType(), _jsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await SendWithErrorHandling(
            () => _httpClient.PatchAsync(BuildUrl($"member/{id}"), content, ct), ct);
        return await HandleResponse<Member>(response, ct);
    }
    /// <summary>
    /// Builds a URL for a single-resource GET request by appending the query string.
    /// </summary>
    /// <param name="resource">The API resource path (e.g. "contact-details/123").</param>
    /// <param name="query">The query string to append.</param>
    /// <returns>The fully constructed GET URL.</returns>
    private string BuildGetUrl(string resource, string? query)
    {
        return string.IsNullOrEmpty(query) ? $"{BuildUrl(resource)}" : $"{BuildUrl(resource)}?{query}";
    }

    /// <summary>
    /// Builds a URL for a list endpoint with pagination limit and optional query parameters.
    /// </summary>
    /// <param name="resource">The API resource path (e.g. "member").</param>
    /// <param name="query">Optional query string for field selection and filters.</param>
    /// <param name="paging">
    /// Optional page to fetch. With a page, the URL carries its <c>limit</c> and <c>page</c>
    /// (easyVerein ignores <c>offset</c>); without, it requests the maximum page size so that
    /// all pages can be followed.
    /// </param>
    /// <returns>The fully constructed list URL.</returns>
    private string BuildListUrl(string resource, string? query, PageRequest? paging)
    {
        var pagingQuery = paging is null
            ? $"limit={PageRequest.MaxLimit}"
            : $"limit={paging.Limit}&page={paging.Page}";
        return string.IsNullOrEmpty(query)
            ? $"{BuildUrl(resource)}?{pagingQuery}"
            : $"{BuildUrl(resource)}?{query}&{pagingQuery}";
    }

    /// <summary>
    /// Builds the base URL for an API resource including the versioned API path.
    /// </summary>
    /// <param name="resource">The API resource path.</param>
    /// <param name="apiVersionOverride">Optional API version override.</param>
    /// <returns>The fully constructed resource URL.</returns>
    private string BuildUrl(string resource, string? apiVersionOverride = null)
    {
        return $"{_config.GetVersionedBaseUrl(apiVersionOverride)}/{resource}";
    }

    /// <summary>
    /// Ensures the HTTP response indicates success; throws on authentication failure or other errors.
    /// </summary>
    /// <param name="response">The HTTP response to check.</param>
    /// <param name="ct">Cancellation token.</param>
    private async Task EnsureSuccessOrThrowAsync(HttpResponseMessage response, CancellationToken ct)
    {
        // NFR-001: Fehlerbehandlung bei ungültigen API-Tokens
        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
        {
            throw new UnauthorizedAccessException(
                $"Authentifizierung fehlgeschlagen (HTTP {(int)response.StatusCode}). " +
                "Bitte prüfen Sie Ihren API-Token.");
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase}): {body}", null, response.StatusCode);
        }
    }

    /// <summary>
    /// Fetches a paginated list endpoint. With a page request, exactly one page is fetched and
    /// <c>next</c> tells whether more pages exist. The total comes from the API's <c>count</c>
    /// (v1.x); v2.0 sends none, so it is computed on the last page and unknown before.
    /// Without a page request, all pages are followed and returned as a single complete page (US-0064).
    /// </summary>
    /// <typeparam name="T">The entity type of the list items.</typeparam>
    /// <param name="initialUrl">The URL of the first (or requested) page.</param>
    /// <param name="paging">Optional page request; <c>null</c> fetches all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requested page, or all results as a single page.</returns>
    private async Task<PagedResult<T>> HandleListResponseWithPagination<T>(
        string initialUrl, PageRequest? paging, CancellationToken ct)
    {
        if (paging is not null)
        {
            var single = await FetchListPageAsync<T>(initialUrl, ct);
            var items = single?.Results ?? new List<T>();
            var hasMore = single?.Next is not null;
            var totalCount = single?.Count
                ?? (hasMore ? null : ((paging.Page - PageRequest.FirstPage) * paging.Limit) + items.Count);
            return new PagedResult<T>(items.AsReadOnly(), totalCount, hasMore, paging.Page, paging.Limit);
        }

        var allResults = new List<T>();
        string? url = initialUrl;

        while (url != null)
        {
            var page = await FetchListPageAsync<T>(url, ct);

            if (page?.Results != null)
                allResults.AddRange(page.Results);

            url = page?.Next;
        }

        return PagedResult<T>.FromCompleteList(allResults.AsReadOnly());
    }

    /// <summary>
    /// Fetches and deserializes a single page of a list endpoint.
    /// </summary>
    /// <typeparam name="T">The entity type of the list items.</typeparam>
    /// <param name="url">The URL of the page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The deserialized page, or <c>null</c> for an empty body.</returns>
    /// <exception cref="UnauthorizedAccessException">The API rejected the token.</exception>
    /// <exception cref="HttpRequestException">The API answered with an error status.</exception>
    /// <exception cref="InvalidOperationException">Network failure or timeout.</exception>
    /// <exception cref="JsonException">The body is not a valid list response.</exception>
    private async Task<ApiListResponse<T>?> FetchListPageAsync<T>(string url, CancellationToken ct)
    {
        var response = await SendWithErrorHandling(
            () => _httpClient.GetAsync(url, ct), ct);

        await EnsureSuccessOrThrowAsync(response, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<ApiListResponse<T>>(content, _jsonOptions);
    }

    /// <summary>
    /// Deserializes a successful HTTP response into the specified type.
    /// </summary>
    /// <typeparam name="T">The target deserialization type.</typeparam>
    /// <param name="response">The HTTP response to deserialize.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The deserialized object of type <typeparamref name="T"/>.</returns>
    private async Task<T> HandleResponse<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureSuccessOrThrowAsync(response, ct);

        var single = await response.Content.ReadFromJsonAsync<T>(_jsonOptions, ct);
        return single ?? throw new InvalidOperationException("Leere API-Antwort.");
    }

    /// <summary>
    /// Executes an HTTP request with error handling for network failures and timeouts (NFR-002).
    /// </summary>
    /// <param name="request">A factory that produces the HTTP request task.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The HTTP response message.</returns>
    private async Task<HttpResponseMessage> SendWithErrorHandling(
        Func<Task<HttpResponseMessage>> request, CancellationToken ct)
    {
        try
        {
            return await request();
        }
        catch (HttpRequestException ex) when (ex.InnerException is System.Net.Sockets.SocketException)
        {
            // NFR-002: Netzwerkfehler
            throw new InvalidOperationException(
                "Netzwerkfehler: Verbindung zum easyVerein-Server konnte nicht hergestellt werden. " +
                "Bitte prüfen Sie Ihre Internetverbindung.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // NFR-002: Timeout
            throw new InvalidOperationException(
                "Zeitüberschreitung: Die easyVerein-API hat nicht rechtzeitig geantwortet.", ex);
        }
    }
}

/// <summary>
/// API response wrapper for paginated list endpoints.
/// </summary>
/// <typeparam name="T">The entity type contained in the results.</typeparam>
internal class ApiListResponse<T>
{
    /// <summary>
    /// Gets or sets the total number of results available.
    /// </summary>
    public int? Count { get; set; }

    /// <summary>
    /// Gets or sets the URL for the next page of results, or <c>null</c> if this is the last page.
    /// </summary>
    public string? Next { get; set; }

    /// <summary>
    /// Gets or sets the URL for the previous page of results, or <c>null</c> if this is the first page.
    /// </summary>
    public string? Previous { get; set; }

    /// <summary>
    /// Gets or sets the list of results on the current page.
    /// </summary>
    public List<T> Results { get; set; } = new();
}
