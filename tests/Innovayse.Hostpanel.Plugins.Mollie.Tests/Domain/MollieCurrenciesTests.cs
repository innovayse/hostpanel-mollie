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

    /// <summary>Decimal text is read back to the same minor units, and a missing or broken text is no amount.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="text">The text Mollie wrote.</param>
    /// <param name="expected">The minor units, or <see langword="null"/>.</param>
    [Theory]
    [InlineData("EUR", "10.50", 1050L)]
    [InlineData("EUR", "0.05", 5L)]
    [InlineData("JPY", "1050", 1050L)]
    [InlineData("EUR", null, null)]
    [InlineData("EUR", "ten", null)]
    public void ToMinor_ReadsTheDecimalText(string alpha, string? text, long? expected)
    {
        var currency = MollieCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, MollieCurrencies.ToMinor(text, currency));
    }

    /// <summary>A currency is found by its code in any case, and an unsupported one is not found.</summary>
    [Fact]
    public void FromAlpha_FindsASupportedCurrencyInAnyCase()
    {
        Assert.Equal("978", MollieCurrencies.FromAlpha("eur")!.Numeric);
        Assert.Null(MollieCurrencies.FromAlpha("AMD"));
        Assert.Null(MollieCurrencies.FromAlpha(null));
    }

    /// <summary>No code is listed twice, so a lookup is never ambiguous.</summary>
    [Fact]
    public void All_ListsEveryCodeOnce()
    {
        Assert.Equal(MollieCurrencies.All.Count, MollieCurrencies.All.Select(c => c.Alpha).Distinct().Count());
        Assert.Equal(MollieCurrencies.All.Count, MollieCurrencies.All.Select(c => c.Numeric).Distinct().Count());
    }
}
