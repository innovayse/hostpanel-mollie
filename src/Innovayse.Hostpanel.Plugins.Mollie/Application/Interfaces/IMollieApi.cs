using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to Mollie. The application layer depends on this port, never on the HTTP client behind
/// it.
/// </summary>
internal interface IMollieApi
{
    /// <summary>Creates a payment. Mollie answers with the payment id and the checkout page to send the payer
    /// to.</summary>
    /// <param name="instruction">The payment to start.</param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="customerId">
    /// The Mollie customer the method is saved for, which makes the payment the first of a series, or
    /// <see langword="null"/> for a payment that saves nothing.
    /// </param>
    /// <param name="idempotencyKey">
    /// The idempotency key; the same key returns the first payment instead of creating another.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created payment.</returns>
    Task<MolliePayment> CreatePaymentAsync(
        PaymentInstruction instruction,
        MollieCurrency currency,
        string? customerId,
        string idempotencyKey,
        CancellationToken ct);

    /// <summary>
    /// Creates the first payment of a customer with no amount, so the payer only enters a method to store.
    /// </summary>
    /// <param name="currency">The currency of the zero amount.</param>
    /// <param name="customerId">The Mollie customer the method is saved for.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <param name="idempotencyKey">The idempotency key of this session.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created payment, which carries the page to send the payer to.</returns>
    Task<MolliePayment> CreateSaveMethodPaymentAsync(
        MollieCurrency currency, string customerId, string returnUrl, string idempotencyKey, CancellationToken ct);

    /// <summary>Reads a payment.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment.</returns>
    Task<MolliePayment> GetPaymentAsync(string paymentId, CancellationToken ct);

    /// <summary>Cancels a payment that is not settled.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The cancelled payment.</returns>
    Task<MolliePayment> CancelPaymentAsync(string paymentId, CancellationToken ct);

    /// <summary>Refunds a paid payment, fully or partly.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="hostRefundId">
    /// The host's refund id, stored in the refund's metadata so a retry can find it, or <see langword="null"/> for
    /// none.
    /// </param>
    /// <param name="idempotencyKey">The idempotency key of this refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<MollieRefund> CreateRefundAsync(
        string paymentId,
        MollieCurrency currency,
        long amountMinor,
        string? hostRefundId,
        string idempotencyKey,
        CancellationToken ct);

    /// <summary>Lists the refunds of a payment, one page.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The first page of refunds, which says whether more exist.</returns>
    Task<MollieRefundPage> ListRefundsAsync(string paymentId, CancellationToken ct);

    /// <summary>Reads one refund of a payment.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="refundId">The Mollie refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<MollieRefund> GetRefundAsync(string paymentId, string refundId, CancellationToken ct);

    /// <summary>Creates the customer of a client.</summary>
    /// <param name="clientReference">The host's stable reference for the client.</param>
    /// <param name="email">The client's e-mail address, or <see langword="null"/>.</param>
    /// <param name="name">The client's name, or <see langword="null"/>.</param>
    /// <param name="idempotencyKey">The idempotency key; the same key returns the first customer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The customer id; <see langword="null"/> when Mollie answered without one.</returns>
    Task<string?> CreateCustomerAsync(
        string clientReference, string? email, string? name, string idempotencyKey, CancellationToken ct);

    /// <summary>Lists the mandates of a customer, newest first, one page.</summary>
    /// <param name="customerId">The Mollie customer id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The mandates; empty when the customer has none.</returns>
    Task<IReadOnlyList<MollieMandate>> ListMandatesAsync(string customerId, CancellationToken ct);

    /// <summary>Reads one mandate of a customer.</summary>
    /// <param name="customerId">The Mollie customer id.</param>
    /// <param name="mandateId">The Mollie mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The mandate.</returns>
    Task<MollieMandate> GetMandateAsync(string customerId, string mandateId, CancellationToken ct);

    /// <summary>Revokes a mandate, so it can no longer be charged.</summary>
    /// <param name="customerId">The Mollie customer id.</param>
    /// <param name="mandateId">The Mollie mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the mandate is revoked.</returns>
    Task RevokeMandateAsync(string customerId, string mandateId, CancellationToken ct);

    /// <summary>Creates a payment that charges a mandate without the payer present.</summary>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="amountMinor">The amount to charge, in minor units.</param>
    /// <param name="description">The text on the payer's statement.</param>
    /// <param name="customerId">The Mollie customer.</param>
    /// <param name="mandateId">The mandate to charge.</param>
    /// <param name="chargeKey">
    /// The host's idempotency key, kept in the metadata so the charge can be found again.
    /// </param>
    /// <param name="idempotencyKey">The idempotency key of the call; the same key returns the first payment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created payment.</returns>
    Task<MolliePayment> CreateRecurringPaymentAsync(
        MollieCurrency currency,
        long amountMinor,
        string description,
        string customerId,
        string mandateId,
        string chargeKey,
        string idempotencyKey,
        CancellationToken ct);

    /// <summary>Lists the payments of a customer, newest first, one page.</summary>
    /// <param name="customerId">The Mollie customer id.</param>
    /// <param name="from">The cursor of the page, or <see langword="null"/> for the first page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page of payments, which names the cursor of the next page when more exist.</returns>
    Task<MolliePaymentPage> ListCustomerPaymentsAsync(string customerId, string? from, CancellationToken ct);

    /// <summary>
    /// Lists the ids of the payment methods enabled for the profile of the API key. It is the cheapest authenticated
    /// read, so it also tells whether the key is accepted.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The ids of the enabled methods; empty when none is enabled.</returns>
    Task<IReadOnlyList<string>> ListMethodsAsync(CancellationToken ct);
}
