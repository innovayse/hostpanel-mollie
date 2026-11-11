namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>The shape of a Mollie payment id, so an id from outside is checked before it is used.</summary>
internal static class MolliePaymentIds
{
    /// <summary>The prefix every payment id starts with.</summary>
    private const string Prefix = "tr_";

    /// <summary>The longest payment id this plugin accepts, prefix included; Mollie's are far shorter.</summary>
    private const int MaxLength = 64;

    /// <summary>Tells whether a text has the shape of a payment id: <c>tr_</c> and then ASCII letters and digits.</summary>
    /// <param name="value">The text to check; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it looks like a payment id.</returns>
    public static bool IsPaymentId(string? value)
    {
        return value is not null
            && value.Length > Prefix.Length
            && value.Length <= MaxLength
            && value.StartsWith(Prefix, StringComparison.Ordinal)
            && value.Skip(Prefix.Length).All(char.IsAsciiLetterOrDigit);
    }
}
