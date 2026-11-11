using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>Builds the idempotency keys Mollie deduplicates a create-payment or refund call by.</summary>
internal static class MollieRequestIds
{
    /// <summary>The prefix of the key of a create-payment call.</summary>
    public const string PaymentPrefix = "payment";

    /// <summary>The prefix of the key of a refund call.</summary>
    public const string RefundPrefix = "refund";

    /// <summary>The separator between the fields that are hashed; none of them can contain a line break, so two different sets never hash alike.</summary>
    private const char FieldSeparator = '\n';

    /// <summary>
    /// Builds the key for creating a payment. It is a digest of everything that defines the payment, so the same request
    /// repeated after a timeout returns the first payment, while a request with a changed amount, currency, return address
    /// or webhook address is a new key and never gets the earlier payment back. The full digest is used and nothing is cut
    /// off, so two long order numbers that differ only at the end cannot collide.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="currencyAlpha">The alpha code of the currency.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <param name="webhookUrl">The address Mollie notifies, or <see langword="null"/> when none is set.</param>
    /// <returns>The key.</returns>
    public static string ForPayment(string orderNumber, long amountMinor, string currencyAlpha, string returnUrl, string? webhookUrl)
    {
        var text = string.Join(
            FieldSeparator,
            orderNumber,
            amountMinor.ToString(CultureInfo.InvariantCulture),
            currencyAlpha,
            returnUrl,
            webhookUrl ?? string.Empty);
        return $"hostpanel-{PaymentPrefix}-{Digest(text)}";
    }

    /// <summary>Builds a key for one refund. It is new on every call: two refunds of the same amount are both legitimate.</summary>
    /// <returns>The key.</returns>
    public static string ForRefund()
    {
        return $"hostpanel-{RefundPrefix}-{Digest(Guid.NewGuid().ToString("N"))}";
    }

    /// <summary>
    /// Builds the key for a refund from the host's stable refund id. The host reuses the id on every retry of one refund
    /// and gives another refund another id, so a retry returns the first refund instead of making a second one. The id is
    /// digested whole, never cut, so two ids that share a beginning stay two operations.
    /// </summary>
    /// <param name="refundId">The host's refund id, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ForRefund(string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);
        return $"hostpanel-{RefundPrefix}-{Digest(refundId)}";
    }

    /// <summary>Hashes a text to lower-case hexadecimal.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character SHA-256 digest.</returns>
    private static string Digest(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
