using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>
/// The ids this plugin keeps, reads from a webhook or puts in a path: a Mollie customer, mandate or payment id. Each
/// is a short prefix and ASCII letters and digits, so none can carry a character that changes a path, a query or a
/// store key.
/// </summary>
internal static class MollieIdentifiers
{
    /// <summary>The prefix of a customer id.</summary>
    private const string CustomerPrefix = "cst_";

    /// <summary>The prefix of a payment id.</summary>
    private const string PaymentPrefix = "tr_";

    /// <summary>The prefix of a mandate id.</summary>
    private const string MandatePrefix = "mdt_";

    /// <summary>The prefix of a refund id.</summary>
    private const string RefundPrefix = "re_";

    /// <summary>The longest id accepted, which is far above what Mollie writes.</summary>
    private const int MaxLength = 64;

    /// <summary>Tells whether a text is a Mollie customer id.</summary>
    /// <param name="id">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>cst_</c> followed by letters and digits.</returns>
    public static bool IsCustomerId([NotNullWhen(true)] string? id)
    {
        return IsId(id, CustomerPrefix);
    }

    /// <summary>Tells whether a text is a Mollie mandate id.</summary>
    /// <param name="id">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>mdt_</c> followed by letters and digits.</returns>
    public static bool IsMandateId([NotNullWhen(true)] string? id)
    {
        return IsId(id, MandatePrefix);
    }

    /// <summary>Tells whether a text is a Mollie payment id.</summary>
    /// <param name="id">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>tr_</c> followed by letters and digits.</returns>
    public static bool IsPaymentId([NotNullWhen(true)] string? id)
    {
        return IsId(id, PaymentPrefix);
    }

    /// <summary>Tells whether a text is a Mollie refund id.</summary>
    /// <param name="id">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>re_</c> followed by letters and digits.</returns>
    public static bool IsRefundId([NotNullWhen(true)] string? id)
    {
        return IsId(id, RefundPrefix);
    }

    /// <summary>Tells whether a text is a prefix followed by at least one letter or digit and nothing else.</summary>
    /// <param name="id">The text; may be <see langword="null"/>.</param>
    /// <param name="prefix">The prefix the id must start with.</param>
    /// <returns><see langword="true"/> when the text is such an id within the length limit.</returns>
    private static bool IsId([NotNullWhen(true)] string? id, string prefix)
    {
        return id is not null
            && id.Length > prefix.Length
            && id.Length <= MaxLength
            && id.StartsWith(prefix, StringComparison.Ordinal)
            && id[prefix.Length..].All(char.IsAsciiLetterOrDigit);
    }
}
