namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>A payment as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The Mollie payment id; the gateway order id of this plugin.</param>
/// <param name="Status">The payment status word exactly as Mollie wrote it, for example <c>open</c>.</param>
/// <param name="CheckoutUrl">The page the payer is sent to, or <see langword="null"/> when Mollie named none.</param>
/// <param name="CurrencyCode">The alphabetic currency code of the payment amount, or <see langword="null"/> when missing.</param>
/// <param name="Value">The payment amount as decimal text with a dot, or <see langword="null"/> when missing.</param>
/// <param name="IsCancelable">Whether Mollie says the payment can still be cancelled.</param>
internal sealed record MolliePayment(
    string? Id,
    string? Status,
    string? CheckoutUrl,
    string? CurrencyCode,
    string? Value,
    bool IsCancelable)
{
    /// <summary>
    /// Tells whether this answer is for the payment that was asked about. Every use of an answer checks it first, so an answer
    /// for another payment is never paid, cancelled or refunded in the name of the one asked for.
    /// </summary>
    /// <param name="requestedId">The payment id the host asked about.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
