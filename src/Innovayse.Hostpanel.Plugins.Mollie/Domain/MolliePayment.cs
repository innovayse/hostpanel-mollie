namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>A payment as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The Mollie payment id; the gateway order id of this plugin.</param>
/// <param name="Status">The payment status word exactly as Mollie wrote it, for example <c>open</c>.</param>
/// <param name="CheckoutUrl">The page the payer is sent to, or <see langword="null"/> when Mollie named none.</param>
/// <param name="CurrencyCode">
/// The alphabetic currency code of the payment amount, or <see langword="null"/> when missing.
/// </param>
/// <param name="Value">The payment amount as decimal text with a dot, or <see langword="null"/> when missing.</param>
/// <param name="IsCancelable">Whether Mollie says the payment can still be cancelled.</param>
/// <param name="RemainingValue">
/// The part of the payment that can still be refunded, as decimal text with a dot, or <see langword="null"/> when
/// Mollie does not say (it names it only for a payment that can be refunded).
/// </param>
/// <param name="RemainingCurrencyCode">
/// The alphabetic currency code of the remaining amount, or <see langword="null"/> when missing.
/// </param>
/// <param name="SequenceType">
/// The sequence type word of the payment: <c>oneoff</c>, <c>first</c> or <c>recurring</c>; <see langword="null"/> when
/// Mollie names none.
/// </param>
/// <param name="CustomerId">The customer the payment belongs to, or <see langword="null"/> for none.</param>
/// <param name="MandateId">
/// The mandate a first payment created or a recurring payment charged, or <see langword="null"/> for none.
/// </param>
/// <param name="ChargedBackValue">
/// The total charged back on the payment, as decimal text with a dot, or <see langword="null"/> when Mollie names none
/// (it names it only when the total is not zero).
/// </param>
/// <param name="ChargedBackCurrencyCode">
/// The alphabetic currency code of the charged back amount, or <see langword="null"/> when missing.
/// </param>
/// <param name="ChargeKey">
/// The idempotency key of the host's stored charge that the plugin wrote into the metadata, or <see langword="null"/>.
/// </param>
internal sealed record MolliePayment(
    string? Id,
    string? Status,
    string? CheckoutUrl,
    string? CurrencyCode,
    string? Value,
    bool IsCancelable,
    string? RemainingValue = null,
    string? RemainingCurrencyCode = null,
    string? SequenceType = null,
    string? CustomerId = null,
    string? MandateId = null,
    string? ChargeKey = null,
    string? ChargedBackValue = null,
    string? ChargedBackCurrencyCode = null)
{
    /// <summary>
    /// Tells whether this answer is for the payment that was asked about. Every use of an answer checks it first, so an
    /// answer for another payment is never paid, cancelled or refunded in the name of the one asked for.
    /// </summary>
    /// <param name="requestedId">The payment id the host asked about.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
