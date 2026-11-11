using System.Text;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Mollie payment gateway plugin. A payment is a Mollie payment the payer completes on Mollie's own checkout page; the
/// plugin reads its state when the host asks for the status, cancels it while it is unsettled, and refunds it on request.
/// It also answers the Mollie webhook the host forwards to the callback route declared in <c>plugin.json</c>
/// (<see cref="IPluginEndpoints"/>). Configured from the admin Integrations page through the
/// <c>integration:mollie:*</c> settings.
/// </summary>
public sealed class MolliePaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin, IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "mollie";

    /// <summary>The callback path declared in <c>plugin.json</c> under <c>api.callbacks</c>; the host serves it at <c>/api/plugins/mollie/callback/webhook</c>.</summary>
    public const string WebhookRoute = "/webhook";

    /// <summary>The currency used until an administrator picks another, so a fresh install charges nothing unexpected.</summary>
    private const string DefaultCurrency = "EUR";

    /// <summary>The <c>mode</c> setting value that selects the test API key.</summary>
    private const string TestModeName = "test";

    /// <summary>The <c>mode</c> setting value that selects the live API key.</summary>
    private const string LiveModeName = "live";

    /// <summary>The HTTP status Mollie answers for a payment it does not know.</summary>
    private const int NotFoundStatus = 404;

    /// <summary>The HTTP status Mollie answers when a payment cannot be cancelled.</summary>
    private const int UnprocessableStatus = 422;

    /// <summary>The media type of every webhook answer: Mollie reads only the status.</summary>
    private const string TextPlain = "text/plain; charset=utf-8";

    /// <summary>The acknowledgement body of an accepted delivery.</summary>
    private const string Acknowledged = "OK";

    /// <summary>The body of a delivery without a usable payment id.</summary>
    private const string InvalidPaymentId = "Invalid payment id";

    /// <summary>The body of a delivery for a payment Mollie does not know under the configured key.</summary>
    private const string UnknownPayment = "Unknown payment";

    /// <summary>The body answered when Mollie could not be asked, so Mollie sends the delivery again.</summary>
    private const string Unavailable = "Verification is unavailable";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<MolliePaymentGateway> _logger;

    /// <summary>HTTP client used for every call to Mollie.</summary>
    private readonly HttpClient _http;

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public MolliePaymentGateway(
        IConfiguration configuration,
        ILogger<MolliePaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId))
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the activator only ever
    /// sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for Mollie calls.</param>
    internal MolliePaymentGateway(
        IConfiguration configuration,
        ILogger<MolliePaymentGateway> logger,
        HttpClient httpClient)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // https only: the payer is sent back to this address, so it must not travel in clear.
        if (!Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri) || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        var currency = ConfiguredCurrency();
        var webhookUrl = ConfiguredWebhookUrl();
        var payment = await CreateClient().CreatePaymentAsync(
            instruction,
            currency,
            webhookUrl,
            MollieRequestIds.ForPayment(instruction.OrderNumber, instruction.AmountMinor, currency.Alpha, instruction.ReturnUrl, webhookUrl),
            ct);

        // The payer is sent to whatever address Mollie names; only a Mollie address may be handed to the host.
        if (string.IsNullOrEmpty(payment.Id) || !MollieHosts.IsMollieHttpsUrl(payment.CheckoutUrl))
        {
            throw new MollieApiException("create payment", MollieApiException.TransportFailure, null);
        }

        return new PaymentSession(payment.Id, payment.CheckoutUrl!);
    }

    /// <inheritdoc/>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        try
        {
            return MolliePaymentStatusMapper.Map(await CreateClient().GetPaymentAsync(gatewayOrderId, ct));
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            // The payment is unknown to Mollie: treated as declined, like a payment that never completed.
            return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.Title);
        }
    }

    /// <inheritdoc/>
    public async Task<PaymentCancelResult> CancelPaymentAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        var client = CreateClient();

        MolliePayment payment;
        try
        {
            payment = await client.GetPaymentAsync(gatewayOrderId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            // A payment Mollie does not know holds nothing to cancel.
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
        }

        if (MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown) == MolliePaymentStatus.Canceled)
        {
            return new PaymentCancelResult(PaymentCancelOutcome.AlreadyCancelled, payment.Id);
        }

        if (!payment.IsCancelable)
        {
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, payment.Id);
        }

        try
        {
            await client.CancelPaymentAsync(gatewayOrderId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == UnprocessableStatus)
        {
            // The payment settled between the read and the cancel.
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, payment.Id);
        }

        return new PaymentCancelResult(PaymentCancelOutcome.Cancelled, payment.Id);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call gets a fresh <c>Idempotency-Key</c>: two refunds of the same
    /// amount are both legitimate. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        return await RefundCoreAsync(gatewayOrderId, amountMinor, null, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> is kept in the refund's metadata and is also the idempotency key.
    /// A retry first looks the id up among the refunds of the payment and answers the reference of the one found, so a
    /// retry never refunds twice even long after Mollie has forgotten the idempotency key.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // A blank id would protect nothing and match every refund that carries no id, so it is refused before any call.
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        return await RefundCoreAsync(instruction.GatewayOrderId, instruction.AmountMinor, instruction.RefundId, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Mollie posts only the payment id, so the plugin takes nothing from the request on trust: it fetches the payment from
    /// Mollie with the configured key and the answer decides. 200 for a payment Mollie confirms, 400 for a body without a
    /// usable id or a payment Mollie does not know, 500 when Mollie could not be asked (so Mollie sends the delivery again).
    /// The SDK gives a callback no way to settle a payment, so the delivery never decides a payment's state: payments
    /// settle through <see cref="GetStatusAsync"/>, which the host's reconciliation polls and which always reads Mollie.
    /// </remarks>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.Area != PluginArea.Callback || call.Method != PluginRouteMethod.Post || call.Route != WebhookRoute)
        {
            // The host only forwards declared callback routes; this guards a call made some other way.
            return PluginReply.Problem(404, "route_not_found");
        }

        var paymentId = MollieWebhookParser.ParsePaymentId(call.Body.Span);
        if (paymentId is null)
        {
            return Text(400, InvalidPaymentId);
        }

        MolliePayment payment;
        try
        {
            payment = await CreateClient().GetPaymentAsync(paymentId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            _logger.LogWarning("A Mollie webhook named a payment Mollie does not know and was ignored");
            return Text(400, UnknownPayment);
        }
        catch (Exception ex) when (ex is MollieApiException or InvalidOperationException)
        {
            // Neither a confirmation nor a rejection: a non 2xx answer makes Mollie deliver again. Only the exception type
            // is logged, since its text can carry a vendor answer.
            _logger.LogError("A Mollie webhook could not be verified: {Failure}", ex.GetType().Name);
            return Text(500, Unavailable);
        }

        _logger.LogInformation("Mollie payment {PaymentId} was reported and reads {Status}", paymentId, payment.Status);
        return Text(200, Acknowledged);
    }

    /// <summary>Refunds a paid payment.</summary>
    /// <param name="gatewayOrderId">The Mollie payment id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="hostRefundId">The host's stable refund id, or <see langword="null"/> when the caller has none.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The Mollie refund id; the same one on a repeat under the same host refund id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">The payment is not paid, so there is nothing to refund.</exception>
    /// <exception cref="MollieApiException">Mollie refused the refund or could not be reached, or the refund did not happen.</exception>
    private async Task<string> RefundCoreAsync(string gatewayOrderId, long amountMinor, string? hostRefundId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "A refund amount must be positive.");
        }

        var client = CreateClient();
        var payment = await client.GetPaymentAsync(gatewayOrderId, ct);
        var currency = MollieCurrencies.FromAlpha(payment.CurrencyCode);
        if (currency is null || MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown) != MolliePaymentStatus.Paid)
        {
            throw new InvalidOperationException("Mollie: the payment is not paid, so it cannot be refunded.");
        }

        if (hostRefundId is not null)
        {
            // A refund already made under this id is the answer of a retry; the idempotency key alone only covers a short time.
            var earlier = (await client.ListRefundsAsync(gatewayOrderId, ct))
                .FirstOrDefault(r => r.HostRefundId == hostRefundId && IsAccepted(r));
            if (earlier?.Id is not null)
            {
                return earlier.Id;
            }
        }

        var key = hostRefundId is null ? MollieRequestIds.ForRefund() : MollieRequestIds.ForRefund(hostRefundId);
        var refund = await client.CreateRefundAsync(gatewayOrderId, currency, amountMinor, hostRefundId, key, ct);
        if (string.IsNullOrEmpty(refund.Id) || !IsAccepted(refund))
        {
            _logger.LogWarning("Mollie refund of payment {PaymentId} ended with status {Status}", gatewayOrderId, refund.Status);
            throw new MollieApiException("create refund", MollieApiException.TransportFailure, refund.Status);
        }

        return refund.Id;
    }

    /// <summary>Tells whether a refund is one that moves, or has moved, money back.</summary>
    /// <param name="refund">The refund as Mollie reports it.</param>
    /// <returns><see langword="false"/> for a failed, cancelled or unknown status, which must never be reported as done.</returns>
    private static bool IsAccepted(MollieRefund refund)
    {
        return MollieWire.Parse(refund.Status, MollieRefundStatus.Unknown)
            is MollieRefundStatus.Queued or MollieRefundStatus.Pending or MollieRefundStatus.Processing or MollieRefundStatus.Refunded;
    }

    /// <summary>Builds a plain text answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(int status, string body)
    {
        return PluginReply.Raw(status, Encoding.UTF8.GetBytes(body), TextPlain);
    }

    /// <summary>
    /// Gets the low-level client for the plugin's current settings. It holds no state beyond the key, so it is built per
    /// call and a changed setting takes effect at once.
    /// </summary>
    /// <returns>A configured <see cref="IMollieApi"/>.</returns>
    /// <exception cref="InvalidOperationException">The key of the mode is missing or does not belong to the mode.</exception>
    private IMollieApi CreateClient()
    {
        var mode = ConfiguredMode();
        var settingKey = mode == MollieMode.Test ? MollieConfigKeys.TestApiKey : MollieConfigKeys.LiveApiKey;
        var apiKey = Require(settingKey);

        // A live key in test mode (or the reverse) is refused before any call; the message names the setting, never the key.
        if (!MollieApiKeys.Matches(mode, apiKey))
        {
            throw new InvalidOperationException($"Mollie: the '{settingKey}' setting must start with '{MollieApiKeys.Prefix(mode)}'.");
        }

        return new MollieApiClient(_http, apiKey, _logger);
    }

    /// <summary>Reads the <c>mode</c> setting; an empty one means test, so a half-configured plugin moves no real money.</summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">The setting holds something other than <c>test</c> or <c>live</c>.</exception>
    private MollieMode ConfiguredMode()
    {
        var raw = GetConfig(MollieConfigKeys.Mode)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return MollieMode.Test;
        }

        return raw.ToLowerInvariant() switch
        {
            TestModeName => MollieMode.Test,
            LiveModeName => MollieMode.Live,
            _ => throw new InvalidOperationException($"Mollie: the 'mode' setting must be '{TestModeName}' or '{LiveModeName}'."),
        };
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to euros.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">The setting names a currency Mollie does not settle in.</exception>
    private MollieCurrency ConfiguredCurrency()
    {
        var raw = GetConfig(MollieConfigKeys.Currency);
        var alpha = string.IsNullOrWhiteSpace(raw) ? DefaultCurrency : raw.Trim();
        return MollieCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException($"Mollie: '{alpha}' is not a currency Mollie settles in.");
    }

    /// <summary>Reads the optional <c>webhook_url</c> setting.</summary>
    /// <returns>The address, or <see langword="null"/> when the setting is empty and Mollie is not given one.</returns>
    /// <exception cref="InvalidOperationException">The setting is not an absolute https address.</exception>
    private string? ConfiguredWebhookUrl()
    {
        var raw = GetConfig(MollieConfigKeys.WebhookUrl)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"Mollie: the '{MollieConfigKeys.WebhookUrl}' setting must be an absolute https address.");
        }

        return raw;
    }

    /// <summary>Reads a required setting, throwing when it is not configured.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The setting's value.</returns>
    /// <exception cref="InvalidOperationException">The setting is missing or empty.</exception>
    private string Require(string key)
    {
        var value = GetConfig(key);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Mollie: '{key}' setting is required.")
            : value;
    }
}
