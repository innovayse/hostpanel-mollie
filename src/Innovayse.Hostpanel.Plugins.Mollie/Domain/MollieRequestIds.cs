using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>
/// Builds the idempotency keys Mollie deduplicates a create-payment, create-customer, refund or charge call by.
/// </summary>
internal static class MollieRequestIds
{
    /// <summary>The prefix of the key of a create-payment call.</summary>
    private const string PaymentPrefix = "payment";

    /// <summary>The prefix of the key of a refund call.</summary>
    private const string RefundPrefix = "refund";

    /// <summary>The prefix of the key of a create-customer call.</summary>
    private const string CustomerPrefix = "customer";

    /// <summary>The prefix of the key of a stored charge.</summary>
    private const string ChargePrefix = "charge";

    /// <summary>The prefix of the key of a session that stores a payment method.</summary>
    private const string SaveMethodPrefix = "savemethod";

    /// <summary>
    /// The separator between the fields that are hashed; none of them can contain a line break, so two different sets
    /// never hash alike.
    /// </summary>
    private const char FieldSeparator = '\n';

    /// <summary>
    /// Builds the key for creating a payment. It is a digest of everything that defines the payment, so the same
    /// request repeated after a timeout returns the first payment, while a request with a changed amount, currency,
    /// return address or customer is a new key and never gets the earlier payment back. The full digest is used and
    /// nothing is cut off, so two long order numbers that differ only at the end cannot collide.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="currencyAlpha">The alpha code of the currency.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <param name="customerId">
    /// The customer the method is saved for, or <see langword="null"/> for a payment that saves nothing.
    /// </param>
    /// <returns>The key.</returns>
    public static string ForPayment(
        string orderNumber, long amountMinor, string currencyAlpha, string returnUrl, string? customerId)
    {
        var text = string.Join(
            FieldSeparator,
            orderNumber,
            amountMinor.ToString(CultureInfo.InvariantCulture),
            currencyAlpha,
            returnUrl,
            customerId ?? string.Empty);
        return $"hostpanel-{PaymentPrefix}-{Digest(text)}";
    }

    /// <summary>
    /// Builds a key for one refund. It is new on every call: two refunds of the same amount are both legitimate.
    /// </summary>
    /// <returns>The key.</returns>
    public static string ForRefund()
    {
        return $"hostpanel-{RefundPrefix}-{Digest(Guid.NewGuid().ToString("N"))}";
    }

    /// <summary>
    /// Builds the key for a refund from the host's stable refund id. The host reuses the id on every retry of one
    /// refund and gives another refund another id, so a retry returns the first refund instead of making a second one.
    /// The id is digested whole, never cut, so two ids that share a beginning stay two operations.
    /// </summary>
    /// <param name="refundId">The host's refund id, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ForRefund(string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);
        return $"hostpanel-{RefundPrefix}-{Digest(refundId)}";
    }

    /// <summary>
    /// Builds the key for creating the Mollie customer of a client. Two creates for one client within the hour Mollie
    /// remembers a key for return the same customer, so two calls at the same moment cannot make two customers. The
    /// same text, kept whole, is also the name under which the plugin store keeps the customer.
    /// </summary>
    /// <param name="clientReference">The host's stable reference for the client.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="clientReference"/> is null, empty or white
    /// space.</exception>
    public static string ForCustomer(string clientReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientReference);
        return $"hostpanel-{CustomerPrefix}-{Digest(clientReference)}";
    }

    /// <summary>
    /// Builds the key for one stored charge from the host's idempotency key. The host reuses its key on every retry of
    /// one attempt, so a retry returns the first payment instead of charging a second time.
    /// </summary>
    /// <param name="idempotencyKey">The host's idempotency key, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="idempotencyKey"/> is null, empty or white space.</exception>
    public static string ForCharge(string idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        return $"hostpanel-{ChargePrefix}-{Digest(idempotencyKey)}";
    }

    /// <summary>
    /// Builds a key for one session that stores a payment method. It is new on every call: every session is its own
    /// payment.
    /// </summary>
    /// <returns>The key.</returns>
    public static string ForSaveMethod()
    {
        return $"hostpanel-{SaveMethodPrefix}-{Digest(Guid.NewGuid().ToString("N"))}";
    }

    /// <summary>Hashes a text to lower-case hexadecimal.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character SHA-256 digest.</returns>
    private static string Digest(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
