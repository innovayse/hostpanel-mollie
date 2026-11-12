using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Mollie payment gateway plugin. A payment is a Mollie payment the payer completes on Mollie's own checkout page; the
/// plugin reads its state when the host asks for the status, cancels it while it is unsettled, and refunds it on request.
/// It has no webhook: the SDK gives a callback no way to settle a payment, so settlement is the host's polling of
/// <see cref="GetStatusAsync"/>, which always reads Mollie's own state. Configured from the admin Integrations page
/// through the <c>integration:mollie:*</c> settings.
/// </summary>
public sealed class MolliePaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "mollie";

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

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<MolliePaymentGateway> _logger;

    /// <summary>HTTP client used for every call to Mollie.</summary>
    private readonly HttpClient _http;

    /// <summary>The SDK helper every call to Mollie is sent and read through, on the system clock.</summary>
    private readonly PluginHttp _pluginHttp = new(TimeProvider.System);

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
        var payment = await CreateClient().CreatePaymentAsync(
            instruction,
            currency,
            MollieRequestIds.ForPayment(instruction.OrderNumber, instruction.AmountMinor, currency.Alpha, instruction.ReturnUrl),
            ct);

        // The payer is sent to whatever address Mollie names; only a Mollie address may be handed to the host.
        if (string.IsNullOrEmpty(payment.Id) || !MollieHosts.IsMollieHttpsUrl(payment.CheckoutUrl))
        {
            throw new MollieApiException("create payment", MollieApiException.TransportFailure, null);
        }

        return new PaymentSession(payment.Id, payment.CheckoutUrl!);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Mollie does not know the payment under the key of the mode, but does under the other mode's key.</exception>
    /// <exception cref="MollieApiException">Mollie refused the call, or the look under the other mode's key, for a reason other than a missing payment, or could not be reached.</exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        try
        {
            return MolliePaymentStatusMapper.Map(await CreateClient().GetPaymentAsync(gatewayOrderId, ct), gatewayOrderId, _logger);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            await ThrowWhenInTheOtherModeAsync(gatewayOrderId, ct);

            // The payment is unknown to Mollie: treated as declined, like a payment that never completed.
            return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.Title);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Mollie does not know the payment under the key of the mode but does under the other mode's key, or the answer is for another payment.</exception>
    /// <exception cref="MollieApiException">Mollie refused the call, or the look under the other mode's key, for a reason other than a missing payment, or could not be reached.</exception>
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
            await ThrowWhenInTheOtherModeAsync(gatewayOrderId, ct);

            // A payment Mollie does not know holds nothing to cancel.
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
        }

        if (!payment.IsFor(gatewayOrderId))
        {
            throw new InvalidOperationException("Mollie: the answer is not for the payment that was asked for, so it cannot be cancelled.");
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

    /// <summary>Tells whether a refund status is one that moves, or has moved, money back.</summary>
    /// <param name="status">The parsed refund status.</param>
    /// <returns><see langword="false"/> for a failed, cancelled or unknown status, which must never be reported as done.</returns>
    private static bool IsAccepted(MollieRefundStatus status)
    {
        return status is MollieRefundStatus.Queued or MollieRefundStatus.Pending or MollieRefundStatus.Processing or MollieRefundStatus.Refunded;
    }

    /// <summary>Refunds a paid payment.</summary>
    /// <param name="gatewayOrderId">The Mollie payment id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="hostRefundId">The host's stable refund id, or <see langword="null"/> when the caller has none.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The Mollie refund id; the same one on a repeat under the same host refund id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">The answer is for another payment, the payment is not paid, is in a currency this plugin does not settle in, or has more refunds than one page lists.</exception>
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
        if (!payment.IsFor(gatewayOrderId))
        {
            throw new InvalidOperationException("Mollie: the answer is not for the payment that was asked for, so it cannot be refunded.");
        }

        if (MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown) != MolliePaymentStatus.Paid)
        {
            throw new InvalidOperationException("Mollie: the payment is not paid, so it cannot be refunded.");
        }

        var currency = MollieCurrencies.FromAlpha(payment.CurrencyCode)
            ?? throw new InvalidOperationException("Mollie: the payment is in a currency this plugin does not settle in, so it cannot be refunded.");

        if (hostRefundId is not null)
        {
            var earlier = await FindEarlierRefundAsync(client, gatewayOrderId, hostRefundId, ct);
            if (earlier is not null)
            {
                return earlier;
            }
        }

        var key = hostRefundId is null ? MollieRequestIds.ForRefund() : MollieRequestIds.ForRefund(hostRefundId);
        var refund = await client.CreateRefundAsync(gatewayOrderId, currency, amountMinor, hostRefundId, key, ct);
        var status = MollieWire.Parse(refund.Status, MollieRefundStatus.Unknown);
        if (string.IsNullOrEmpty(refund.Id) || !IsAccepted(status))
        {
            _logger.LogWarning("Mollie refund of payment {PaymentId} ended with status {Status}", gatewayOrderId, status);
            throw new MollieApiException("create refund", MollieApiException.TransportFailure, status.ToString());
        }

        return refund.Id;
    }

    /// <summary>Looks for a refund already made under the host's refund id, which is the answer of a retry.</summary>
    /// <param name="client">The client to ask with.</param>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="hostRefundId">The host's refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The id of the earlier refund, or <see langword="null"/> when none was made.</returns>
    /// <exception cref="InvalidOperationException">The id is not on the first page and more pages exist, so a retry cannot be told from a new refund.</exception>
    private static async Task<string?> FindEarlierRefundAsync(IMollieApi client, string paymentId, string hostRefundId, CancellationToken ct)
    {
        var page = await client.ListRefundsAsync(paymentId, ct);
        var earlier = page.Refunds.FirstOrDefault(
            r => r.HostRefundId == hostRefundId && IsAccepted(MollieWire.Parse(r.Status, MollieRefundStatus.Unknown)));
        if (earlier?.Id is not null)
        {
            return earlier.Id;
        }

        // Failing closed: refunding again could pay the payer twice.
        if (page.HasMore)
        {
            throw new InvalidOperationException("Mollie: the payment has more refunds than one page lists, so a retry cannot be told from a new refund.");
        }

        return null;
    }

    /// <summary>
    /// Called when Mollie does not know a payment under the key of the current mode. If the key of the other mode is saved and
    /// Mollie knows the payment under it, the payment was made in the other mode, which is a setup mistake the administrator
    /// must see, not a payment that never completed. Only a missing payment under the other key counts as "not there"; any other
    /// answer (a refused key, a rate limit, an outage, a timeout) is raised, since the question was not answered.
    /// </summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the check is done.</returns>
    /// <exception cref="InvalidOperationException">The payment exists under the other mode's key.</exception>
    /// <exception cref="MollieApiException">Mollie refused the look under the other key for a reason other than a missing payment, or could not be reached.</exception>
    private async Task ThrowWhenInTheOtherModeAsync(string paymentId, CancellationToken ct)
    {
        var mode = ConfiguredMode();
        var other = mode == MollieMode.Test ? MollieMode.Live : MollieMode.Test;
        if (!HasUsableApiKey(other))
        {
            return;
        }

        try
        {
            await CreateClient(other).GetPaymentAsync(paymentId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            return;
        }

        throw new InvalidOperationException(
            $"Mollie: the payment exists in {ModeName(other)} mode, but the plugin is set to {ModeName(mode)} mode. Set the 'mode' setting to match the payment.");
    }

    /// <summary>Gets the low-level client for the plugin's current mode.</summary>
    /// <returns>A configured <see cref="IMollieApi"/>.</returns>
    /// <exception cref="InvalidOperationException">The mode setting is not understood, or the key of the mode is missing or does not belong to it.</exception>
    private IMollieApi CreateClient()
    {
        return CreateClient(ConfiguredMode());
    }

    /// <summary>
    /// Gets the low-level client for the key of one mode. It holds no state beyond the key, so it is built per call and a
    /// changed setting takes effect at once. This is the only place a client is built.
    /// </summary>
    /// <param name="mode">The mode whose key authorises the calls.</param>
    /// <returns>A configured <see cref="IMollieApi"/>.</returns>
    /// <exception cref="InvalidOperationException">The key of the mode is missing or does not belong to the mode.</exception>
    private IMollieApi CreateClient(MollieMode mode)
    {
        var settingKey = ApiKeySetting(mode);
        var apiKey = ConfiguredApiKey(mode)
            ?? throw new InvalidOperationException($"Mollie: '{settingKey}' setting is required.");

        // A live key in test mode (or the reverse) is refused before any call; the message names the setting, never the key.
        if (!MollieApiKeys.Matches(mode, apiKey))
        {
            throw new InvalidOperationException($"Mollie: the '{settingKey}' setting must start with '{MollieApiKeys.Prefix(mode)}'.");
        }

        return new MollieApiClient(_http, _pluginHttp, apiKey, _logger);
    }

    /// <summary>Tells whether the key of a mode is saved and has the shape of that mode's key.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns><see langword="true"/> when a client for the mode can be built.</returns>
    private bool HasUsableApiKey(MollieMode mode)
    {
        var apiKey = ConfiguredApiKey(mode);
        return apiKey is not null && MollieApiKeys.Matches(mode, apiKey);
    }

    /// <summary>Reads the API key of a mode, without the spaces a pasted key often carries.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The trimmed key, or <see langword="null"/> when the setting is empty.</returns>
    private string? ConfiguredApiKey(MollieMode mode)
    {
        var value = GetConfig(ApiKeySetting(mode))?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Gets the setting key that holds the API key of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The setting key.</returns>
    private static string ApiKeySetting(MollieMode mode)
    {
        return mode == MollieMode.Test ? MollieConfigKeys.TestApiKey : MollieConfigKeys.LiveApiKey;
    }

    /// <summary>Gets the name of a mode as the <c>mode</c> setting writes it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    private static string ModeName(MollieMode mode)
    {
        return mode == MollieMode.Test ? TestModeName : LiveModeName;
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
}
