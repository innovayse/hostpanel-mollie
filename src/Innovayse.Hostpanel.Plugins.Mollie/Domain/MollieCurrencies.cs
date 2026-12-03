using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>The currencies Mollie settles in and the conversion between the host's minor units and Mollie's decimal
/// text.</summary>
internal static class MollieCurrencies
{
    /// <summary>Every currency Mollie accepts for payments, from its supported currencies list.</summary>
    private static readonly MollieCurrency[] Supported =
    [
        new("AED", "784"),
        new("AUD", "036"),
        new("BGN", "975"),
        new("BRL", "986"),
        new("CAD", "124"),
        new("CHF", "756"),
        new("CZK", "203"),
        new("DKK", "208"),
        new("EUR", "978"),
        new("GBP", "826"),
        new("HKD", "344"),
        new("HUF", "348"),
        new("ILS", "376"),
        new("ISK", "352"),
        new("JPY", "392"),
        new("MXN", "484"),
        new("MYR", "458"),
        new("NOK", "578"),
        new("NZD", "554"),
        new("PHP", "608"),
        new("PLN", "985"),
        new("RON", "946"),
        new("RUB", "643"),
        new("SEK", "752"),
        new("SGD", "702"),
        new("THB", "764"),
        new("TWD", "901"),
        new("USD", "840"),
        new("ZAR", "710"),
    ];

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when Mollie does not settle in it.</returns>
    public static MollieCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Finds a currency by its ISO 4217 numeric code, the form the host uses.</summary>
    /// <param name="numeric">The code, for example <c>978</c>; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when Mollie does not settle in it.</returns>
    public static MollieCurrency? FromNumeric(string? numeric)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Numeric, numeric, StringComparison.Ordinal));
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

        return PluginMoney.ToDecimalText(amountMinor, currency.MinorDigits);
    }

    /// <summary>Writes the zero amount as the decimal text Mollie expects, for the payment that only stores a payment
    /// method.</summary>
    /// <param name="currency">The currency the amount is in.</param>
    /// <returns>Zero with a dot and exactly the decimals of the currency, for example <c>0.00</c> or
    /// <c>0</c>.</returns>
    public static string ToZeroValueText(MollieCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return PluginMoney.ToDecimalText(0, currency.MinorDigits);
    }

    /// <summary>Reads Mollie's decimal text back into minor units, exactly.</summary>
    /// <param name="value">The value as Mollie wrote it; may be <see langword="null"/>.</param>
    /// <param name="currency">The currency the value is in.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when the text is missing, is anything but digits with a
    /// decimal point between them (no sign, no spaces, no thousands separators, no exponent), is zero, does not fit a
    /// <see langword="long"/> in minor units, or has more decimals than the currency has. It is never rounded: a
    /// rounded amount could make a payment look like the invoice amount.
    /// </returns>
    public static long? ToMinor(string? value, MollieCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (value is null)
        {
            return null;
        }

        try
        {
            var minor = PluginMoney.ToMinorUnits(value, currency.MinorDigits);
            return minor > 0 ? minor : null;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            // A text that is not an amount of this currency is no amount, whatever way it is wrong.
            return null;
        }
    }
}
