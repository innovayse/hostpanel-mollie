using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>One currency Mollie can settle in.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code Mollie uses, for example <c>EUR</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>978</c>.</param>
internal sealed record MollieCurrency(string Alpha, string Numeric)
{
    /// <summary>
    /// Gets how many decimals the currency has (ISO 4217): 2 for cents, 0 for the yen. The host's <c>amountMinor</c> is
    /// the value times ten to this power, and Mollie takes the value with exactly this many decimals. The table is the
    /// SDK's, so the plugin keeps none of its own.
    /// </summary>
    public int MinorDigits => PluginMoney.GetMinorUnitDigits(Numeric);
}
