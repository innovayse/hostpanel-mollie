using System.Net;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Mollie payment gateway plugin. A payment is a Mollie payment the payer completes on Mollie's own checkout page; the
/// plugin reads its state when the host asks for the status, cancels it while it is unsettled, and refunds it on
/// request; a refund Mollie finishes later is reported as pending and read again until it is done. A payment is
/// charged in the currency of its invoice, whichever of the currencies Mollie settles in that is. It keeps payment
/// methods as Mollie customers and mandates, so the host can charge a saved method without
/// the payer present, and it implements <see cref="IPluginStatus"/> so the admin's Test Connection makes a real
/// authenticated call. Settlement is the host reading <see cref="GetStatusAsync(string, CancellationToken)"/>, which
/// always asks Mollie for its own state. A payment is also told to notify the webhook the plugin declares, which only
/// asks the host for that same read sooner (see <see cref="MollieWebhookEndpoint"/>). Configured from the admin
/// Integrations page through the <c>integration:mollie:*</c> settings.
/// </summary>
public sealed class MolliePaymentGateway
    : PaymentGatewayBase,
        IPaymentCancelPlugin,
        IPaymentRefundStatePlugin,
        IStoredCredentialPlugin,
        IPluginStatus,
        IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "mollie";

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

    /// <summary>The plugin-wide store the host provides, which keeps the customers and the default methods.</summary>
    private readonly IPluginStore _store;

    /// <summary>The SDK helper every call to Mollie is sent and read through, on the system clock.</summary>
    private readonly PluginHttp _pluginHttp = new(TimeProvider.System);

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    /// <param name="store">The plugin-wide store the host provides.</param>
    public MolliePaymentGateway(
        IConfiguration configuration,
        ILogger<MolliePaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore store)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), store)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the activator only ever
    /// sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for Mollie calls.</param>
    /// <param name="store">The plugin-wide store.</param>
    internal MolliePaymentGateway(
        IConfiguration configuration,
        ILogger<MolliePaymentGateway> logger,
        HttpClient httpClient,
        IPluginStore store)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _store = store;
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    /// <remarks>
    /// Every currency Mollie settles in is accepted, because the payment is created in the currency of the invoice. The
    /// <c>currency</c> setting is only the default that <see cref="CurrencyCode"/> reports. Never throws, so the host
    /// can ask whatever is saved.
    /// </remarks>
    public bool AcceptsCurrency(string currencyNumeric)
    {
        return MollieCurrencies.FromNumeric(currencyNumeric) is not null;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A payment the host asks to save the method of is the first of a series of its customer, which makes Mollie
    /// create the mandate; the method is then reported by <see cref="GetStatusAsync(string, CancellationToken)"/> once
    /// the payment is paid. The payer's e-mail address goes in as the billing e-mail.
    /// </remarks>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        RequireHttpsReturnUrl(instruction.ReturnUrl, nameof(instruction));

        // Only a reference that is a Mollie customer id can be saved for; the host fills it whenever it asks to save.
        var customerId = instruction.SavePaymentMethod && MollieIdentifiers.IsCustomerId(instruction.CustomerRef)
            ? instruction.CustomerRef
            : null;
        var currency = CurrencyOf(instruction.Currency);
        var key = MollieRequestIds.ForPayment(
            instruction.OrderNumber, instruction.AmountMinor, currency.Alpha, instruction.ReturnUrl, customerId);
        var payment = await CreateClient().CreatePaymentAsync(instruction, currency, customerId, key, ct);

        var (id, checkoutUrl) = RequireMollieCheckout(payment);
        return new PaymentSession(id, checkoutUrl);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A payment Mollie does not know is raised, never read as declined: a key of another profile or organisation reads
    /// the same way, and a decline is only ever a state Mollie reports itself. A paid first payment that created a
    /// mandate also reports the stored method.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Mollie does not know the payment under the key of the mode, but does under the other mode's key.
    /// </exception>
    /// <exception cref="MollieApiException">
    /// Mollie does not know the payment, or refused the call, or the look under the other mode's key, or could not be
    /// reached.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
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
            throw;
        }

        var status = MolliePaymentStatusMapper.Map(payment, gatewayOrderId, _logger);
        if (status.State != GatewayPaymentState.Paid)
        {
            return status;
        }

        var saved = await new MollieStoredMethods(client, _store).SavedMethodOfAsync(payment, ct);
        return saved is null ? status : status with { SavedMethod = saved };
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The check behind the admin's Test Connection button: it asks Mollie for the methods enabled for the profile of
    /// the API key of the mode, so a wrong key shows as unavailable and a profile with no method as degraded. A setting
    /// that is missing or not understood is unavailable too. The detail never carries a key or a vendor text.
    /// </remarks>
    public async Task<PluginStatusReport> GetStatusAsync(CancellationToken ct)
    {
        MollieMode mode;
        IMollieApi client;
        try
        {
            mode = ConfiguredMode();
            _ = ConfiguredCurrency();
            client = CreateClient(mode);
        }
        catch (InvalidOperationException ex)
        {
            return new PluginStatusReport(PluginHealth.Unavailable, ex.Message);
        }

        try
        {
            return MollieConnectionReports.For(mode, await client.ListMethodsAsync(ct));
        }
        catch (MollieApiException ex) when (IsRefusedKey(ex))
        {
            return new PluginStatusReport(PluginHealth.Unavailable, $"Mollie refused the {ModeName(mode)} API key.");
        }
        catch (MollieApiException ex)
        {
            return new PluginStatusReport(PluginHealth.Unavailable, $"Mollie could not be asked: {ex.Message}");
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// Mollie does not know the payment under the key of the mode but does under the other mode's key, or the answer is
    /// for another payment.
    /// </exception>
    /// <exception cref="MollieApiException">
    /// Mollie refused the call, or the look under the other mode's key, for a reason other than a missing payment, or
    /// could not be reached.
    /// </exception>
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
            throw new InvalidOperationException(
                "Mollie: the answer is not for the payment that was asked for, so it cannot be cancelled.");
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
    /// amount are both legitimate. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/>
    /// instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        var refund = await RefundCoreAsync(gatewayOrderId, amountMinor, null, null, ct);

        // The core only returns a refund that has an id.
        return refund.Id ?? throw new MollieApiException(
            "create refund", MollieApiException.TransportFailure, null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> is kept in the refund's metadata and is also the idempotency
    /// key. A retry first looks the id up among the refunds of the payment and answers the reference of the one found,
    /// so a retry never refunds twice even long after Mollie has forgotten the idempotency key. A refund for more than
    /// the payment still holds is refused before it is sent.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        return (await StartRefundAsync(instruction, ct)).GatewayReference;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The same refund as <see cref="RefundAsync(RefundInstruction, CancellationToken)"/>, answered with where it
    /// stands: <c>refunded</c> is completed, while <c>queued</c>, <c>pending</c> and <c>processing</c> are pending, so
    /// the host keeps the amount reserved and asks <see cref="GetRefundStateAsync"/> again. A refund that is not
    /// accepted is raised, never reported as done.
    /// </remarks>
    /// <exception cref="ArgumentException">The refund id is blank or the currency is not a Mollie one.</exception>
    public async Task<PaymentRefundResult> StartRefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // A blank id would protect nothing and match every refund that carries no id, so it is refused before any call.
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        var refund = await RefundCoreAsync(
            instruction.GatewayOrderId, instruction.AmountMinor, instruction.RefundId, instruction.Currency, ct);
        return StateOf(refund) ?? throw new MollieApiException(
            "create refund", MollieApiException.TransportFailure, MollieRefundStatus.Unknown.ToString());
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the refund the reference names and changes nothing. A status this plugin does not know is raised, since
    /// the state is then not known, and the host asks again.
    /// </remarks>
    /// <exception cref="ArgumentException">The reference is not a Mollie refund id.</exception>
    /// <exception cref="InvalidOperationException">
    /// The answer is for another refund, or has a status that is not known.
    /// </exception>
    /// <exception cref="MollieApiException">Mollie refused the call or could not be reached.</exception>
    public async Task<PaymentRefundResult> GetRefundStateAsync(
        RefundInstruction instruction, string gatewayReference, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.GatewayOrderId);
        if (!MollieIdentifiers.IsRefundId(gatewayReference))
        {
            throw new ArgumentException("The reference is not a Mollie refund id.", nameof(gatewayReference));
        }

        var refund = await CreateClient().GetRefundAsync(instruction.GatewayOrderId, gatewayReference, ct);
        if (!string.Equals(refund.Id, gatewayReference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Mollie: the answer is not for the refund that was asked for.");
        }

        return MollieWire.Parse(refund.Status, MollieRefundStatus.Unknown) switch
        {
            MollieRefundStatus.Failed or MollieRefundStatus.Canceled => PaymentRefundResult.Failed(gatewayReference),
            MollieRefundStatus.Unknown => throw new InvalidOperationException(
                "Mollie: the refund has a status this plugin does not know, so its state is not known."),
            _ => StateOf(refund)!,
        };
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The one route the plugin declares is Mollie's payment webhook. It settles nothing: it only asks the host to read
    /// the payment named in the body again, and answers <c>200</c> whatever arrives.
    /// </remarks>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        return await new MollieWebhookEndpoint().HandleAsync(call, ct);
    }

    /// <inheritdoc/>
    public async Task<CredentialCustomerResult> EnsureCustomerAsync(
        CredentialCustomerContext context, CancellationToken ct)
    {
        return await new MollieStoredMethods(CreateClient(), _store).EnsureCustomerAsync(context, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The session is a first payment of the customer with no amount to pay, completed by the payer on Mollie's own
    /// page, so the mode is <see cref="SaveMethodMode.Redirect"/>. The payment id is the session id. A zero amount is
    /// what Mollie supports for a card; a bank account mandate is created by saving the method during a payment
    /// instead.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The customer is not a Mollie customer id or the return URL is not an absolute https address.
    /// </exception>
    /// <exception cref="MollieApiException">
    /// Mollie refused the call, could not be reached, or named a page that is not its own, which is never followed.
    /// </exception>
    public async Task<SaveMethodSession> BeginSaveMethodAsync(SaveMethodContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!MollieIdentifiers.IsCustomerId(context.CustomerRef))
        {
            throw new ArgumentException("The customer is not a Mollie customer id.", nameof(context));
        }

        RequireHttpsReturnUrl(context.ReturnUrl, nameof(context));

        var payment = await CreateClient().CreateSaveMethodPaymentAsync(
            ConfiguredCurrency(), context.CustomerRef, context.ReturnUrl, MollieRequestIds.ForSaveMethod(), ct);

        var (id, checkoutUrl) = RequireMollieCheckout(payment);
        return new SaveMethodSession(id, SaveMethodMode.Redirect, null, checkoutUrl);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A session Mollie does not know is answered as nothing saved, like an abandoned one, so completing a session
    /// again never throws for a session that is gone.
    /// </remarks>
    public async Task<SavedMethodResult> CompleteSaveMethodAsync(string sessionId, CancellationToken ct)
    {
        return await new MollieStoredMethods(CreateClient(), _store).CompleteAsync(sessionId, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A card charge is settled at once, while a direct debit or a PayPal charge may stay pending for days, so a charge
    /// Mollie has accepted but not settled is <see cref="StoredChargeOutcome.Pending"/> and the host resolves it
    /// through
    /// <see cref="FindChargeAsync(string, string, CancellationToken)"/>. The charge is in the currency the host names,
    /// whichever of the currencies Mollie settles in that is.
    /// </remarks>
    /// <exception cref="ArgumentException">Mollie does not settle in the currency of the charge.</exception>
    public async Task<StoredChargeResult> ChargeAsync(StoredChargeInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        var currency = MollieCurrencies.FromNumeric(instruction.Currency)
            ?? throw new ArgumentException(
                "Mollie does not settle in the currency of the charge.", nameof(instruction));

        return await new MollieStoredCharges(CreateClient(), _logger).ChargeAsync(instruction, currency, ct);
    }

    /// <inheritdoc/>
    public async Task<StoredChargeLookup> FindChargeAsync(
        string customerRef, string idempotencyKey, CancellationToken ct)
    {
        return await new MollieStoredCharges(CreateClient(), _logger).FindAsync(customerRef, idempotencyKey, ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SavedMethod>> ListMethodsAsync(string customerRef, CancellationToken ct)
    {
        return await new MollieStoredMethods(CreateClient(), _store).ListAsync(customerRef, ct);
    }

    /// <inheritdoc/>
    public async Task SetDefaultMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await new MollieStoredMethods(CreateClient(), _store).SetDefaultAsync(customerRef, methodRef, ct);
    }

    /// <inheritdoc/>
    public async Task RemoveMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await new MollieStoredMethods(CreateClient(), _store).RemoveAsync(customerRef, methodRef, ct);
    }

    /// <summary>Tells whether a failure is Mollie refusing the API key.</summary>
    /// <param name="failure">The failure of the read of the enabled methods.</param>
    /// <returns><see langword="true"/> for the status 401 or 403.</returns>
    private static bool IsRefusedKey(MollieApiException failure)
    {
        return failure.HttpStatus is (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden;
    }

    /// <summary>Tells whether a refund status is one that moves, or has moved, money back.</summary>
    /// <param name="status">The parsed refund status.</param>
    /// <returns>
    /// <see langword="false"/> for a failed, cancelled or unknown status, which must never be reported as done.
    /// </returns>
    private static bool IsAccepted(MollieRefundStatus status)
    {
        return status is MollieRefundStatus.Queued
            or MollieRefundStatus.Pending
            or MollieRefundStatus.Processing
            or MollieRefundStatus.Refunded;
    }

    /// <summary>
    /// Takes the id and the checkout page of a payment Mollie created. The payer is sent to whatever address Mollie
    /// names, so only a Mollie address may be handed to the host.
    /// </summary>
    /// <param name="payment">The created payment.</param>
    /// <returns>The payment id and the https checkout address on Mollie.</returns>
    /// <exception cref="MollieApiException">The answer has no id, or names a page that is not Mollie's.</exception>
    private static (string Id, string CheckoutUrl) RequireMollieCheckout(MolliePayment payment)
    {
        if (payment.Id is { Length: > 0 } id
            && payment.CheckoutUrl is { } checkoutUrl
            && MollieHosts.IsMollieHttpsUrl(checkoutUrl))
        {
            return (id, checkoutUrl);
        }

        throw new MollieApiException("create payment", MollieApiException.TransportFailure, null);
    }

    /// <summary>Refuses a return address that is not an absolute https address.</summary>
    /// <param name="returnUrl">The address the payer is sent back to.</param>
    /// <param name="parameterName">The name of the argument that held it, for the exception.</param>
    /// <exception cref="ArgumentException">The address is not an absolute https address.</exception>
    private static void RequireHttpsReturnUrl(string returnUrl, string parameterName)
    {
        // https only: the payer is sent back to this address, so it must not travel in clear.
        if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out var returnUri) || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", parameterName);
        }
    }

    /// <summary>Refunds a paid payment.</summary>
    /// <param name="gatewayOrderId">The Mollie payment id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="hostRefundId">The host's stable refund id, or <see langword="null"/> when the caller has
    /// none.</param>
    /// <param name="currencyNumeric">
    /// The ISO 4217 numeric code of the currency the host says the payment was charged in, or <see langword="null"/>
    /// from an older host.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accepted Mollie refund; the same one on a repeat under the same host refund id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">
    /// The answer is for another payment, the payment is not paid, is in a currency this plugin does not settle in,
    /// does not say how much of it can still be refunded, would be refunded for more than that, or has more refunds
    /// than one page lists, or is in another currency than the host says.
    /// </exception>
    /// <exception cref="MollieApiException">
    /// Mollie refused the refund or could not be reached, or the refund did not happen.
    /// </exception>
    private async Task<MollieRefund> RefundCoreAsync(
        string gatewayOrderId, long amountMinor, string? hostRefundId, string? currencyNumeric, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amountMinor), amountMinor, "A refund amount must be positive.");
        }

        var client = CreateClient();
        var payment = await client.GetPaymentAsync(gatewayOrderId, ct);
        if (!payment.IsFor(gatewayOrderId))
        {
            throw new InvalidOperationException(
                "Mollie: the answer is not for the payment that was asked for, so it cannot be refunded.");
        }

        if (MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown) != MolliePaymentStatus.Paid)
        {
            throw new InvalidOperationException("Mollie: the payment is not paid, so it cannot be refunded.");
        }

        var currency = MollieCurrencies.FromAlpha(payment.CurrencyCode)
            ?? throw new InvalidOperationException(
                "Mollie: the payment is in a currency this plugin does not settle in, so it cannot be refunded.");

        // The amounts of the host are in the currency it says; refunding them in another currency would move the
        // wrong sum.
        if (currencyNumeric is not null && !string.Equals(currencyNumeric, currency.Numeric, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Mollie: the payment is not in the currency the refund is in, so it cannot be refunded.");
        }

        if (hostRefundId is not null)
        {
            var earlier = await FindEarlierRefundAsync(client, gatewayOrderId, hostRefundId, ct);
            if (earlier is not null)
            {
                return earlier;
            }
        }

        // After the look for an earlier refund: a retry of a refund that went through finds less remaining than before.
        RequireRefundable(payment, currency, amountMinor);

        var key = hostRefundId is null ? MollieRequestIds.ForRefund() : MollieRequestIds.ForRefund(hostRefundId);
        var refund = await client.CreateRefundAsync(gatewayOrderId, currency, amountMinor, hostRefundId, key, ct);
        var status = MollieWire.Parse(refund.Status, MollieRefundStatus.Unknown);
        if (string.IsNullOrEmpty(refund.Id) || !IsAccepted(status))
        {
            _logger.LogWarning(
                "Mollie refund of payment {PaymentId} ended with status {Status}", gatewayOrderId, status);
            throw new MollieApiException("create refund", MollieApiException.TransportFailure, status.ToString());
        }

        return refund;
    }

    /// <summary>Tells where an accepted refund stands, in the host's words.</summary>
    /// <param name="refund">The refund Mollie answered.</param>
    /// <returns>
    /// Completed for a refund that is paid out, pending for one Mollie still works on, or <see langword="null"/> for
    /// any other status, including one without an id.
    /// </returns>
    private static PaymentRefundResult? StateOf(MollieRefund refund)
    {
        if (string.IsNullOrEmpty(refund.Id))
        {
            return null;
        }

        return MollieWire.Parse(refund.Status, MollieRefundStatus.Unknown) switch
        {
            MollieRefundStatus.Refunded => PaymentRefundResult.Completed(refund.Id),
            MollieRefundStatus.Queued or MollieRefundStatus.Pending or MollieRefundStatus.Processing
                => PaymentRefundResult.Pending(refund.Id),
            _ => null,
        };
    }

    /// <summary>
    /// Checks the amount of a refund against what Mollie says can still be refunded of the payment, so an over-refund
    /// is refused here and not left for Mollie to refuse. A payment that does not say it fails closed.
    /// </summary>
    /// <param name="payment">The payment as Mollie reports it.</param>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <exception cref="InvalidOperationException">
    /// The payment does not say how much of it can still be refunded, or the refund would be more than that.
    /// </exception>
    private static void RequireRefundable(MolliePayment payment, MollieCurrency currency, long amountMinor)
    {
        var sameCurrency = string.Equals(
            payment.RemainingCurrencyCode, currency.Alpha, StringComparison.OrdinalIgnoreCase);
        var remainingMinor = sameCurrency ? MollieCurrencies.ToMinor(payment.RemainingValue, currency) : null;
        if (remainingMinor is null)
        {
            throw new InvalidOperationException(
                "Mollie: the payment does not say how much of it can still be refunded, so it cannot be refunded.");
        }

        if (amountMinor > remainingMinor)
        {
            throw new InvalidOperationException("Mollie: the refund would be more than the payment still holds.");
        }
    }

    /// <summary>Looks for a refund already made under the host's refund id, which is the answer of a retry.</summary>
    /// <param name="client">The client to ask with.</param>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="hostRefundId">The host's refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The earlier refund, or <see langword="null"/> when none was made.</returns>
    /// <exception cref="InvalidOperationException">
    /// The id is not on the first page and more pages exist, so a retry cannot be told from a new refund.
    /// </exception>
    private static async Task<MollieRefund?> FindEarlierRefundAsync(
        IMollieApi client, string paymentId, string hostRefundId, CancellationToken ct)
    {
        var page = await client.ListRefundsAsync(paymentId, ct);
        var earlier = page.Refunds.FirstOrDefault(
            r => r.HostRefundId == hostRefundId && IsAccepted(MollieWire.Parse(r.Status, MollieRefundStatus.Unknown)));
        if (earlier?.Id is not null)
        {
            return earlier;
        }

        // Failing closed: refunding again could pay the payer twice.
        if (page.HasMore)
        {
            throw new InvalidOperationException(
                "Mollie: the payment has more refunds than one page lists, so a retry cannot be told "
                + "from a new refund.");
        }

        return null;
    }

    /// <summary>
    /// Called when Mollie does not know a payment under the key of the current mode. If the key of the other mode is
    /// saved and Mollie knows the payment under it, the payment was made in the other mode, which is a setup mistake
    /// the administrator must see, not a payment that never completed. Only a missing payment under the other key
    /// counts as "not there"; any other answer (a refused key, a rate limit, an outage, a timeout) is raised, since the
    /// question was not answered.
    /// </summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the check is done.</returns>
    /// <exception cref="InvalidOperationException">The payment exists under the other mode's key.</exception>
    /// <exception cref="MollieApiException">
    /// Mollie refused the look under the other key for a reason other than a missing payment, or could not be reached.
    /// </exception>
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
            $"Mollie: the payment exists in {ModeName(other)} mode, but the plugin is set to {ModeName(mode)} mode. "
            + "Set the 'mode' setting to match the payment.");
    }

    /// <summary>Gets the low-level client for the plugin's current mode.</summary>
    /// <returns>A configured <see cref="IMollieApi"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The mode setting is not understood, or the key of the mode is missing or does not belong to it.
    /// </exception>
    private IMollieApi CreateClient()
    {
        return CreateClient(ConfiguredMode());
    }

    /// <summary>
    /// Gets the low-level client for the key of one mode. It holds no state beyond the key, so it is built per call and
    /// a changed setting takes effect at once. This is the only place a client is built.
    /// </summary>
    /// <param name="mode">The mode whose key authorises the calls.</param>
    /// <returns>A configured <see cref="IMollieApi"/>.</returns>
    /// <exception cref="InvalidOperationException">The key of the mode is missing or does not belong to the
    /// mode.</exception>
    private IMollieApi CreateClient(MollieMode mode)
    {
        var settingKey = ApiKeySetting(mode);
        var apiKey = ConfiguredApiKey(mode)
            ?? throw new InvalidOperationException($"Mollie: '{settingKey}' setting is required.");

        // A live key in test mode (or the reverse) is refused before any call; the message names the setting, never
        // the key.
        if (!MollieApiKeys.Matches(mode, apiKey))
        {
            throw new InvalidOperationException(
                $"Mollie: the '{settingKey}' setting must start with '{MollieApiKeys.Prefix(mode)}'.");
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

    /// <summary>
    /// Reads the <c>mode</c> setting. An empty one is refused like a wrong one, so a half-configured plugin never
    /// guesses between test and live.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is empty or holds something other than <c>test</c> or <c>live</c>.
    /// </exception>
    private MollieMode ConfiguredMode()
    {
        return GetConfig(MollieConfigKeys.Mode)?.Trim().ToLowerInvariant() switch
        {
            TestModeName => MollieMode.Test,
            LiveModeName => MollieMode.Live,
            _ => throw new InvalidOperationException(
                $"Mollie: the 'mode' setting must be '{TestModeName}' or '{LiveModeName}'."),
        };
    }

    /// <summary>Resolves the currency a payment is charged in.</summary>
    /// <param name="numeric">
    /// The ISO 4217 numeric code the host names, or <see langword="null"/> from an older host.
    /// </param>
    /// <returns>The named currency, or the default of the <c>currency</c> setting when none is named.</returns>
    /// <exception cref="ArgumentException">Mollie does not settle in the named currency.</exception>
    /// <exception cref="InvalidOperationException">
    /// None is named and the default is not set or not understood.
    /// </exception>
    private MollieCurrency CurrencyOf(string? numeric)
    {
        return numeric is null
            ? ConfiguredCurrency()
            : MollieCurrencies.FromNumeric(numeric)
                ?? throw new ArgumentException(
                    "Mollie does not settle in the currency of the payment.", nameof(numeric));
    }

    /// <summary>
    /// Reads the <c>currency</c> setting. An empty one is refused like a wrong one, so a half-configured plugin never
    /// charges in a currency nobody chose.
    /// </summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is empty or names a currency Mollie does not settle in.
    /// </exception>
    private MollieCurrency ConfiguredCurrency()
    {
        var alpha = GetConfig(MollieConfigKeys.Currency)?.Trim();
        if (string.IsNullOrEmpty(alpha))
        {
            throw new InvalidOperationException($"Mollie: the '{MollieConfigKeys.Currency}' setting is required.");
        }

        return MollieCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException($"Mollie: '{alpha}' is not a currency Mollie settles in.");
    }
}
