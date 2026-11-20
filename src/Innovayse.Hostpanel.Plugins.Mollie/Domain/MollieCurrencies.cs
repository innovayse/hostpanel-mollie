using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>The currencies Mollie settles in and the conversion between the host's minor units and Mollie's decimal
/// text.</summary>
internal static class MollieCurrencies
{
    /// <summary>Every currency Mollie accepts for payments, from its supported currencies list.</summary>
    private static readonly MollieCurrency[] Supported =
    [
        new("AED", "784", 2),
        new("AUD", "036", 2),
        new("BGN", "975", 2),
        new("BRL", "986", 2),
        new("CAD", "124", 2),
        new("CHF", "756", 2),
        new("CZK", "203", 2),
        new("DKK", "208", 2),
        new("EUR", "978", 2),
        new("GBP", "826", 2),
        new("HKD", "344", 2),
        new("HUF", "348", 2),
        new("ILS", "376", 2),
        new("ISK", "352", 0),
        new("JPY", "392", 0),
        new("MXN", "484", 2),
        new("MYR", "458", 2),
        new("NOK", "578", 2),
        new("NZD", "554", 2),
        new("PHP", "608", 2),
        new("PLN", "985", 2),
        new("RON", "946", 2),
        new("RUB", "643", 2),
        new("SEK", "752", 2),
        new("SGD", "702", 2),
        new("THB", "764", 2),
        new("TWD", "901", 2),
        new("USD", "840", 2),
        new("ZAR", "710", 2),
    ];

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when Mollie does not settle in it.</returns>
    public static MollieCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Writes an amount in minor units as the decimal text Mollie expects.</summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency the amount is in.</param>
    /// <returns>The value with a dot and exactly the decimals of the currency, for example <c>10.50</c> or
    /// <c>1050</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    public static string ToValueText(long amountMinor, MollieCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "An amount must be positive.");
        }

        var major = amountMinor / Pow10(currency.MinorExponent);
        return major.ToString(
            "F" + currency.MinorExponent.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>Writes the zero amount as the decimal text Mollie expects, for the payment that only stores a payment
    /// method.</summary>
    /// <param name="currency">The currency the amount is in.</param>
    /// <returns>Zero with a dot and exactly the decimals of the currency, for example <c>0.00</c> or
    /// <c>0</c>.</returns>
    public static string ToZeroValueText(MollieCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return 0m.ToString(
            "F" + currency.MinorExponent.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>Reads Mollie's decimal text back into minor units, exactly.</summary>
    /// <param name="value">The value as Mollie wrote it; may be <see langword="null"/>.</param>
    /// <param name="currency">The currency the value is in.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when the text is missing, is anything but digits with an
    /// optional decimal point (no sign, no spaces, no thousands separators, no exponent), is zero, does not fit a
    /// <see langword="long"/>
    /// in minor units, or has more decimals than the currency has. It is never rounded: a rounded amount could make a
    /// payment look like the invoice amount.
    /// </returns>
    public static long? ToMinor(string? value, MollieCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var major))
        {
            return null;
        }

        // The limit is checked before the multiplication, so a huge value is refused instead of overflowing.
        var factor = Pow10(currency.MinorExponent);
        if (major <= 0 || major > long.MaxValue / factor)
        {
            return null;
        }

        var minor = major * factor;
        return minor == decimal.Truncate(minor) ? (long)minor : null;
    }

    /// <summary>Gets ten to the power of a small non-negative exponent as an exact decimal.</summary>
    /// <param name="exponent">The exponent.</param>
    /// <returns>The power.</returns>
    private static decimal Pow10(int exponent)
    {
        var result = 1m;
        for (var i = 0; i < exponent; i++)
        {
            result *= 10m;
        }

        return result;
    }
}
