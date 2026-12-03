using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

/// <summary>
/// Low-level HTTP client for the Mollie API v2 calls this plugin uses: payments, cancellation, refunds, customers,
/// mandates and the enabled methods. It turns every failure into a <see cref="MollieApiException"/> and never logs or
/// reports the API key or a response body.
/// </summary>
internal sealed class MollieApiClient : IMollieApi
{
    /// <summary>The scheme the API key is sent under.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The header that makes a repeated call a no-op at Mollie.</summary>
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>The operation name of the create payment call, for messages.</summary>
    private const string CreatePaymentOperation = "create payment";

    /// <summary>The operation name of the create customer call, for messages.</summary>
    private const string CreateCustomerOperation = "create customer";

    /// <summary>The operation name of the mandate list call, for messages.</summary>
    private const string ListMandatesOperation = "list mandates";

    /// <summary>The operation name of the mandate read call, for messages.</summary>
    private const string GetMandateOperation = "get mandate";

    /// <summary>The operation name of the mandate revocation call, for messages.</summary>
    private const string RevokeMandateOperation = "revoke mandate";

    /// <summary>The operation name of the recurring payment call, for messages.</summary>
    private const string CreateRecurringPaymentOperation = "create recurring payment";

    /// <summary>The operation name of the customer payment list call, for messages.</summary>
    private const string ListCustomerPaymentsOperation = "list customer payments";

    /// <summary>The operation name of the method list call, for messages.</summary>
    private const string ListMethodsOperation = "list methods";

    /// <summary>The most bytes of an answer of Mollie that are read; a longer body is a transport failure.</summary>
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>The longest the headers, and then the body, of one call may take before it fails.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How the JSON answers of Mollie are read: property names are given on the wire records.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>HTTP client used for every call to Mollie.</summary>
    private readonly HttpClient _http;

    /// <summary>The SDK helper that sends under a deadline, checks the final host and reads a bounded body.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>The API key every call is authorised with; never written to a log or an exception message.</summary>
    private readonly string _apiKey;

    /// <summary>Structured logger; the key and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="pluginHttp">The SDK helper every call is sent and read through.</param>
    /// <param name="apiKey">The Mollie API key, test or live.</param>
    /// <param name="logger">Structured logger.</param>
    public MollieApiClient(HttpClient http, PluginHttp pluginHttp, string apiKey, ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        _http = http;
        _pluginHttp = pluginHttp;
        _apiKey = apiKey;
        _logger = logger;
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePayment> CreatePaymentAsync(
        PaymentInstruction instruction,
        MollieCurrency currency,
        string? customerId,
        string idempotencyKey,
        CancellationToken ct)
    {
        var body = MollieRequests.CreatePayment(instruction, currency, customerId);
        var text = await SendAsync(
            HttpMethod.Post, MollieEndpoints.Payments, CreatePaymentOperation, body, idempotencyKey, ct);
        return Read<MolliePaymentWire>(text, CreatePaymentOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePayment> CreateSaveMethodPaymentAsync(
        MollieCurrency currency, string customerId, string returnUrl, string idempotencyKey, CancellationToken ct)
    {
        var body = MollieRequests.SaveMethod(currency, customerId, returnUrl);
        var text = await SendAsync(
            HttpMethod.Post, MollieEndpoints.Payments, CreatePaymentOperation, body, idempotencyKey, ct);
        return Read<MolliePaymentWire>(text, CreatePaymentOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePayment> GetPaymentAsync(string paymentId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.Payment(paymentId), "get payment", null, null, ct);
        return Read<MolliePaymentWire>(text, "get payment").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePayment> CancelPaymentAsync(string paymentId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Delete, MollieEndpoints.Payment(paymentId), "cancel payment", null, null, ct);
        return Read<MolliePaymentWire>(text, "cancel payment").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MollieRefund> CreateRefundAsync(
        string paymentId,
        MollieCurrency currency,
        long amountMinor,
        string? hostRefundId,
        string idempotencyKey,
        CancellationToken ct)
    {
        var body = MollieRequests.Refund(currency, amountMinor, hostRefundId);
        var text = await SendAsync(
            HttpMethod.Post, MollieEndpoints.Refunds(paymentId), "create refund", body, idempotencyKey, ct);
        return Read<MollieRefundWire>(text, "create refund").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MollieRefundPage> ListRefundsAsync(string paymentId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.RefundList(paymentId), "list refunds", null, null, ct);
        return Read<MollieRefundListWire>(text, "list refunds").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MollieRefund> GetRefundAsync(string paymentId, string refundId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.Refund(paymentId, refundId), "get refund", null, null, ct);
        return Read<MollieRefundWire>(text, "get refund").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<string?> CreateCustomerAsync(
        string clientReference, string? email, string? name, string idempotencyKey, CancellationToken ct)
    {
        var body = MollieRequests.Customer(clientReference, email, name);
        var text = await SendAsync(
            HttpMethod.Post, MollieEndpoints.Customers, CreateCustomerOperation, body, idempotencyKey, ct);
        return Read<MollieCustomerWire>(text, CreateCustomerOperation).Id;
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<IReadOnlyList<MollieMandate>> ListMandatesAsync(string customerId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.MandateList(customerId), ListMandatesOperation, null, null, ct);
        return Read<MollieMandateListWire>(text, ListMandatesOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MollieMandate> GetMandateAsync(string customerId, string mandateId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.Mandate(customerId, mandateId), GetMandateOperation, null, null, ct);
        return Read<MollieMandateWire>(text, GetMandateOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task RevokeMandateAsync(string customerId, string mandateId, CancellationToken ct)
    {
        await SendAsync(
            HttpMethod.Delete, MollieEndpoints.Mandate(customerId, mandateId), RevokeMandateOperation, null, null, ct);
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePayment> CreateRecurringPaymentAsync(
        MollieCurrency currency,
        long amountMinor,
        string description,
        string customerId,
        string mandateId,
        string chargeKey,
        string idempotencyKey,
        CancellationToken ct)
    {
        var body = MollieRequests.RecurringPayment(
            currency, amountMinor, description, customerId, mandateId, chargeKey);
        var text = await SendAsync(
            HttpMethod.Post,
            MollieEndpoints.Payments,
            CreateRecurringPaymentOperation,
            body,
            idempotencyKey,
            ct);
        return Read<MolliePaymentWire>(text, CreateRecurringPaymentOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<MolliePaymentPage> ListCustomerPaymentsAsync(
        string customerId, string? from, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MollieEndpoints.CustomerPayments(customerId, from),
            ListCustomerPaymentsOperation,
            null,
            null,
            ct);
        return Read<MolliePaymentListWire>(text, ListCustomerPaymentsOperation).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<IReadOnlyList<string>> ListMethodsAsync(CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, MollieEndpoints.Methods, ListMethodsOperation, null, null, ct);
        return Read<MollieMethodListWire>(text, ListMethodsOperation).ToIds();
    }

    /// <summary>Sends an authorised call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path and query below the API host.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The <c>Idempotency-Key</c>, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token of the caller; a cancellation the caller asked for stays a
    /// cancellation.</param>
    /// <returns>The response body text; empty for an answer without a body.</returns>
    /// <exception cref="MollieApiException">Mollie answered with a failure status, or could not be reached in
    /// time.</exception>
    private async Task<string> SendAsync(
        HttpMethod method,
        string path,
        string operation,
        string? jsonBody,
        string? idempotencyKey,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(MollieEndpoints.BaseAddress + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, _apiKey);
        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey);
        }

        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        try
        {
            using var response = await _pluginHttp.SendAsync(_http, request, RequestTimeout, ct);
            PluginHttp.EnsureFinalHost(response, request.RequestUri!);
            var bytes = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);
            var text = Encoding.UTF8.GetString(bytes);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, (int)response.StatusCode, text);
        }
        catch (PluginHttpException ex)
        {
            throw Transport(operation, ex);
        }
    }

    /// <summary>Maps a failed transport step (timeout, broken connection, wrong host, big body) to the error.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="ex">The SDK exception; its fixed message holds no address, so only its fault is logged.</param>
    /// <returns>The exception to throw.</returns>
    private MollieApiException Transport(string operation, PluginHttpException ex)
    {
        _logger.LogWarning("Mollie {Operation} failed in transport: {Fault}", operation, ex.Fault);
        return new MollieApiException(operation, MollieApiException.TransportFailure, null);
    }

    /// <summary>Builds the exception for a failure answer, taking only the error title from the body.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">The response body text; read for the title and discarded.</param>
    /// <returns>The exception.</returns>
    private MollieApiException Failure(string operation, int httpStatus, string text)
    {
        string? title = null;
        try
        {
            title = JsonSerializer.Deserialize<MollieErrorWire>(text, JsonOptions)?.Title;
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning("Mollie {Operation} answered HTTP {Status} {Title}", operation, httpStatus, title);
        return new MollieApiException(operation, httpStatus, title);
    }

    /// <summary>Reads a success body into a wire record.</summary>
    /// <typeparam name="T">The wire record.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The record.</returns>
    /// <exception cref="MollieApiException">The body is not the JSON the call promises.</exception>
    private static T Read<T>(string text, string operation)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonOptions)
                ?? throw new MollieApiException(operation, MollieApiException.TransportFailure, null);
        }
        catch (JsonException ex)
        {
            throw new MollieApiException(operation, MollieApiException.TransportFailure, null, ex);
        }
    }
}
