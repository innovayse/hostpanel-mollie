using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Charges a stored method, a mandate, and finds a charge again by the host's idempotency key. A card charge is
/// settled at once, while a direct debit or a PayPal charge may stay pending for days, so a charge is reported as taken
/// only once Mollie says the payment is paid, and until then it is pending. The state of the payment is read by the one
/// mapper that reads every payment, so a stored charge and a hosted payment never disagree.
/// </summary>
internal sealed class MollieStoredCharges
{
    /// <summary>The HTTP status Mollie answers for a customer or mandate it does not know.</summary>
    private const int NotFoundStatus = 404;

    /// <summary>The HTTP status Mollie answers when it will not create the payment, for example for a revoked
    /// mandate.</summary>
    private const int UnprocessableStatus = 422;

    /// <summary>The text on the statement of a charge whose invoice reference is blank.</summary>
    private const string FallbackDescription = "Hostpanel charge";

    /// <summary>
    /// How many pages of payments a search for a charge reads before it gives up. A page holds up to 250 payments of
    /// one customer, newest first, and the charge searched for is a recent one, so it is on the first page in practice;
    /// a search that reaches the limit throws instead of answering that the charge does not exist.
    /// </summary>
    private const int MaxSearchPages = 10;

    /// <summary>The calls to Mollie.</summary>
    private readonly IMollieApi _api;

    /// <summary>Logger for the warnings the payment mapper writes.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the stored charges.</summary>
    /// <param name="api">The calls to Mollie.</param>
    /// <param name="logger">Logger for the warnings the payment mapper writes.</param>
    public MollieStoredCharges(IMollieApi api, ILogger logger)
    {
        _api = api;
        _logger = logger;
    }

    /// <summary>
    /// Takes a payment against a mandate. The mandate must be the customer's and able to be charged; a mandate that is
    /// not, and a payment Mollie will not create, are declined.
    /// </summary>
    /// <param name="instruction">The customer, mandate, amount, invoice reference and idempotency key.</param>
    /// <param name="currency">
    /// The currency the plugin charges in, which the caller has checked against the instruction.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the charge stands: succeeded once paid, pending while Mollie waits, declined otherwise.</returns>
    /// <exception cref="ArgumentException">A reference is not an id of Mollie, or the idempotency key is
    /// blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is zero or negative.</exception>
    /// <exception cref="InvalidOperationException">An answer is for another mandate, so nothing is charged.</exception>
    /// <exception cref="MollieApiException">Mollie refused a call for another reason or could not be
    /// reached.</exception>
    public async Task<StoredChargeResult> ChargeAsync(
        StoredChargeInstruction instruction, MollieCurrency currency, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.IdempotencyKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        if (!MollieIdentifiers.IsCustomerId(instruction.CustomerRef)
            || !MollieIdentifiers.IsMandateId(instruction.MethodRef))
        {
            throw new ArgumentException("The customer or the method is not a Mollie id.", nameof(instruction));
        }

        if (!await IsChargeableAsync(instruction.CustomerRef, instruction.MethodRef, ct))
        {
            return Result(StoredChargeOutcome.Declined, null);
        }

        var description = string.IsNullOrWhiteSpace(instruction.InvoiceReference)
            ? FallbackDescription
            : instruction.InvoiceReference;
        MolliePayment payment;
        try
        {
            payment = await _api.CreateRecurringPaymentAsync(
                currency,
                instruction.AmountMinor,
                description,
                instruction.CustomerRef,
                instruction.MethodRef,
                instruction.IdempotencyKey,
                MollieRequestIds.ForCharge(instruction.IdempotencyKey),
                ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == UnprocessableStatus)
        {
            return Result(StoredChargeOutcome.Declined, null);
        }

        var status = MolliePaymentStatusMapper.Map(payment, RequirePaymentId(payment), _logger);
        return Result(OutcomeOf(status), status);
    }

    /// <summary>
    /// Finds the charge made under an idempotency key by reading the payments of the customer and matching the key the
    /// charge stored in its metadata.
    /// </summary>
    /// <param name="customerRef">The Mollie customer id.</param>
    /// <param name="idempotencyKey">The host's idempotency key of the charge.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Whether the charge exists, and how it stands now.</returns>
    /// <exception cref="ArgumentException">The customer is not a Mollie customer id or the key is blank.</exception>
    /// <exception cref="InvalidOperationException">
    /// The payments of the customer run to more pages than a search reads, so a charge that is not found cannot be said
    /// not to exist.
    /// </exception>
    public async Task<StoredChargeLookup> FindAsync(string customerRef, string idempotencyKey, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        if (!MollieIdentifiers.IsCustomerId(customerRef))
        {
            throw new ArgumentException("The customer is not a Mollie customer id.", nameof(customerRef));
        }

        string? from = null;
        for (var page = 0; page < MaxSearchPages; page++)
        {
            var answer = await _api.ListCustomerPaymentsAsync(customerRef, from, ct);
            var payment = answer.Payments.FirstOrDefault(
                p => string.Equals(p.ChargeKey, idempotencyKey, StringComparison.Ordinal));
            if (payment is not null)
            {
                var status = MolliePaymentStatusMapper.Map(payment, RequirePaymentId(payment), _logger);
                var charge = Result(OutcomeOf(status), status);
                return new StoredChargeLookup(
                    true, charge.Outcome, charge.TransactionId, charge.AmountMinor, charge.Currency, null);
            }

            if (answer.After is null)
            {
                return new StoredChargeLookup(false, null, null, null, null, null);
            }

            from = answer.After;
        }

        throw new InvalidOperationException(
            "Mollie: the customer has more payments than a search reads, so the charge cannot be told from none.");
    }

    /// <summary>Tells whether a mandate of a customer exists and can be charged.</summary>
    /// <param name="customerRef">The Mollie customer id.</param>
    /// <param name="methodRef">The Mollie mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Mollie knows the mandate under the customer and it is valid.</returns>
    /// <exception cref="InvalidOperationException">The answer is for another mandate.</exception>
    private async Task<bool> IsChargeableAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        MollieMandate mandate;
        try
        {
            mandate = await _api.GetMandateAsync(customerRef, methodRef, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            return false;
        }

        return mandate.IsFor(methodRef)
            ? mandate.IsUsable
            : throw new InvalidOperationException("Mollie: the answer is not for the mandate that was asked for.");
    }

    /// <summary>Reads the id of a payment Mollie answered, which every payment it answers has.</summary>
    /// <param name="payment">The payment.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">The payment carries no id, so its state cannot be
    /// trusted.</exception>
    private static string RequirePaymentId(MolliePayment payment)
    {
        return string.IsNullOrEmpty(payment.Id)
            ? throw new InvalidOperationException("Mollie: a payment came back without an id.")
            : payment.Id;
    }

    /// <summary>Turns the state the payment mapper reached into the outcome of a stored charge.</summary>
    /// <param name="status">The mapped payment.</param>
    /// <returns>Succeeded for a paid payment, declined for a declined one, otherwise pending.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The state is not a defined one.</exception>
    private static StoredChargeOutcome OutcomeOf(GatewayPaymentStatus status)
    {
        return status.State switch
        {
            GatewayPaymentState.Paid => StoredChargeOutcome.Succeeded,
            GatewayPaymentState.Declined => StoredChargeOutcome.Declined,

            // A charge taken back by the payer holds no money, so it is not a success the host may rely on.
            GatewayPaymentState.Reversed => StoredChargeOutcome.Declined,
            GatewayPaymentState.Pending => StoredChargeOutcome.Pending,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status.State, "Unknown payment state."),
        };
    }

    /// <summary>Builds the result of a charge; the transaction, amount and currency are reported only on
    /// success.</summary>
    /// <param name="outcome">How the charge ended.</param>
    /// <param name="status">The mapped payment, or <see langword="null"/> when there is none.</param>
    /// <returns>The result.</returns>
    private static StoredChargeResult Result(StoredChargeOutcome outcome, GatewayPaymentStatus? status)
    {
        return outcome == StoredChargeOutcome.Succeeded && status is not null
            ? new StoredChargeResult(outcome, status.TransactionId, status.AmountMinor, status.Currency, null)
            : new StoredChargeResult(outcome, null, null, null, null);
    }
}
