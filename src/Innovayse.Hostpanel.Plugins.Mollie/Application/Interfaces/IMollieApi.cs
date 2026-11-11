using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;

/// <summary>The calls this plugin makes to Mollie. The application layer depends on this port, never on the HTTP client behind it.</summary>
internal interface IMollieApi
{
    /// <summary>Creates a payment. Mollie answers with the payment id and the checkout page to send the payer to.</summary>
    /// <param name="instruction">The payment to start.</param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="webhookUrl">The address Mollie notifies when the payment changes, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The idempotency key; the same key returns the first payment instead of creating another.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created payment.</returns>
    Task<MolliePayment> CreatePaymentAsync(
        PaymentInstruction instruction, MollieCurrency currency, string? webhookUrl, string idempotencyKey, CancellationToken ct);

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
    /// <param name="hostRefundId">The host's refund id, stored in the refund's metadata so a retry can find it, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The idempotency key of this refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<MollieRefund> CreateRefundAsync(
        string paymentId, MollieCurrency currency, long amountMinor, string? hostRefundId, string idempotencyKey, CancellationToken ct);

    /// <summary>Lists the refunds of a payment.</summary>
    /// <param name="paymentId">The Mollie payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refunds, empty when there are none.</returns>
    Task<IReadOnlyList<MollieRefund>> ListRefundsAsync(string paymentId, CancellationToken ct);
}
