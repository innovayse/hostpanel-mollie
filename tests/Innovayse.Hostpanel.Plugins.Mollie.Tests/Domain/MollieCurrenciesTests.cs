using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The currency table and the conversion between minor units and Mollie's decimal text.</summary>
public class MollieCurrenciesTests
{
    /// <summary>Minor units become decimal text with the decimals of the currency.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="minor">The amount in minor units.</param>
    /// <param name="expected">The text Mollie expects.</param>
    [Theory]
    [InlineData("EUR", 1050, "10.50")]
    [InlineData("EUR", 5, "0.05")]
    [InlineData("USD", 100, "1.00")]
    [InlineData("JPY", 1050, "1050")]
    [InlineData("ISK", 7, "7")]
    public void ToValueText_WritesTheDecimalsOfTheCurrency(string alpha, long minor, string expected)
    {
        var currency = MollieCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, MollieCurrencies.ToValueText(minor, currency));
    }

    /// <summary>The zero amount is written with exactly the decimals of the currency.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData("EUR", "0.00")]
    [InlineData("JPY", "0")]
    [InlineData("ISK", "0")]
    public void ToZeroValueText_WritesZeroWithTheDecimalsOfTheCurrency(string alpha, string expected)
    {
        var currency = MollieCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, MollieCurrencies.ToZeroValueText(currency));
    }

    /// <summary>An amount that is zero or negative is refused.</summary>
    /// <param name="minor">The amount.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ToValueText_RefusesANonPositiveAmount(long minor)
    {
        var currency = MollieCurrencies.FromAlpha("EUR")!;

        Assert.Throws<ArgumentOutOfRangeException>(() => MollieCurrencies.ToValueText(minor, currency));
    }

    /// <summary>Decimal text is read back to the same minor units, and a missing or broken text, or one with more
    /// decimals than the currency has, is no amount (never rounded).</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="text">The text Mollie wrote.</param>
    /// <param name="expected">The minor units, or <see langword="null"/>.</param>
    [Theory]
    [InlineData("EUR", "10.50", 1050L)]
    [InlineData("EUR", "0.05", 5L)]
    [InlineData("JPY", "1050", 1050L)]
    [InlineData("EUR", "10.500", 1050L)]
    [InlineData("EUR", null, null)]
    [InlineData("EUR", "ten", null)]
    [InlineData("EUR", "10.505", null)]
    [InlineData("EUR", "0.001", null)]
    [InlineData("JPY", "10.5", null)]
    [InlineData("JPY", "9223372036854775807", long.MaxValue)]
    [InlineData("EUR", "92233720368547758.07", long.MaxValue)]
    [InlineData("EUR", ".5", null)]
    [InlineData("EUR", "5.", null)]
    [InlineData("EUR", "-10.50", null)]
    [InlineData("EUR", "0", null)]
    [InlineData("EUR", "0.00", null)]
    [InlineData("EUR", "1,050.00", null)]
    [InlineData("EUR", " 10.50", null)]
    [InlineData("EUR", "1e3", null)]
    [InlineData("EUR", "99999999999999999999999", null)]
    [InlineData("JPY", "9223372036854775808", null)]
    public void ToMinor_ReadsTheDecimalText(string alpha, string? text, long? expected)
    {
        var currency = MollieCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, MollieCurrencies.ToMinor(text, currency));
    }

    /// <summary>The decimals of a currency come from the SDK's ISO 4217 table.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="expected">The decimals of its minor unit.</param>
    [Theory]
    [InlineData("EUR", 2)]
    [InlineData("USD", 2)]
    [InlineData("JPY", 0)]
    [InlineData("ISK", 0)]
    public void MinorDigits_ComeFromTheSdkTable(string alpha, int expected)
    {
        Assert.Equal(expected, MollieCurrencies.FromAlpha(alpha)!.MinorDigits);
    }

    /// <summary>Every currency of the table is known to the SDK, so no conversion fails on a listed one.</summary>
    [Fact]
    public void EveryListedCurrency_IsKnownToTheSdk()
    {
        var alphas = new[]
        {
            "AED", "AUD", "BGN", "BRL", "CAD", "CHF", "CZK", "DKK", "EUR", "GBP", "HKD", "HUF", "ILS", "ISK", "JPY",
            "MXN", "MYR", "NOK", "NZD", "PHP", "PLN", "RON", "RUB", "SEK", "SGD", "THB", "TWD", "USD", "ZAR",
        };

        foreach (var alpha in alphas)
        {
            var currency = MollieCurrencies.FromAlpha(alpha);

            Assert.NotNull(currency);
            Assert.InRange(currency.MinorDigits, 0, 4);
        }
    }

    /// <summary>A currency is found by its code in any case, and an unsupported one is not found.</summary>
    [Fact]
    public void FromAlpha_FindsASupportedCurrencyInAnyCase()
    {
        Assert.Equal("978", MollieCurrencies.FromAlpha("eur")!.Numeric);
        Assert.Null(MollieCurrencies.FromAlpha("AMD"));
        Assert.Null(MollieCurrencies.FromAlpha(null));
    }

    /// <summary>A currency is found by its numeric code, and a code Mollie does not settle in finds nothing.</summary>
    /// <param name="numeric">The numeric code.</param>
    /// <param name="alpha">The alphabetic code expected, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("978", "EUR")]
    [InlineData("392", "JPY")]
    [InlineData("051", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FromNumeric_FindsOnlyAMollieCurrency(string? numeric, string? alpha)
    {
        Assert.Equal(alpha, MollieCurrencies.FromNumeric(numeric)?.Alpha);
    }
}
