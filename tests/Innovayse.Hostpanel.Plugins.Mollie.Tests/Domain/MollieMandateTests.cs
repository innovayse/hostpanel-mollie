using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>A mandate as the plugin shows it: which can be charged, and how each kind of method looks.</summary>
public sealed class MollieMandateTests
{
    /// <summary>Builds a card mandate.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="expiry">The expiry date of the card, or <see langword="null"/>.</param>
    /// <returns>The mandate.</returns>
    private static MollieMandate Card(string? status = "valid", string? expiry = "2030-08-31")
    {
        return new MollieMandate("mdt_card0001", status, "creditcard", "Visa", "1234", expiry, null);
    }

    /// <summary>Only a valid mandate can be charged.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="usable">Whether the mandate can be charged.</param>
    [Theory]
    [InlineData("valid", true)]
    [InlineData("VALID", true)]
    [InlineData("pending", false)]
    [InlineData("invalid", false)]
    [InlineData("revoked", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsUsable_IsTrueOnlyForAValidMandate(string? status, bool usable)
    {
        Assert.Equal(usable, Card(status).IsUsable);
    }

    /// <summary>A card shows its brand, its last digits and its expiry month and year.</summary>
    [Fact]
    public void Card_ShowsBrandDigitsAndExpiry()
    {
        var mandate = Card();

        Assert.Equal("Visa", mandate.Brand);
        Assert.Equal("1234", mandate.Last4);
        Assert.Equal(8, mandate.ExpiryMonth);
        Assert.Equal(2030, mandate.ExpiryYear);
    }

    /// <summary>A card whose expiry is missing or unreadable shows none, which the SDK writes as zero.</summary>
    /// <param name="expiry">The expiry date as Mollie wrote it, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("2030-13-01")]
    public void Card_WithoutAReadableExpiry_ShowsZero(string? expiry)
    {
        var mandate = Card(expiry: expiry);

        Assert.Equal(0, mandate.ExpiryMonth);
        Assert.Equal(0, mandate.ExpiryYear);
    }

    /// <summary>A bank account shows SEPA and the last four characters of its IBAN, and does not expire.</summary>
    [Fact]
    public void BankAccount_ShowsSepaAndTheLastCharactersOfTheIban()
    {
        var mandate = new MollieMandate(
            "mdt_bank0001", "valid", "directdebit", null, null, "2030-08-31", "NL55INGB0000001234");

        Assert.Equal("SEPA", mandate.Brand);
        Assert.Equal("1234", mandate.Last4);
        Assert.Equal(0, mandate.ExpiryMonth);
        Assert.Equal(0, mandate.ExpiryYear);
    }

    /// <summary>An account too short to show four characters of shows none.</summary>
    [Fact]
    public void BankAccount_WithAShortOrMissingAccount_ShowsNoDigits()
    {
        var shortAccount = new MollieMandate("mdt_bank0001", "valid", "directdebit", null, null, null, "NL1");
        var noAccount = new MollieMandate("mdt_bank0002", "valid", "directdebit", null, null, null, null);

        Assert.Null(shortAccount.Last4);
        Assert.Null(noAccount.Last4);
    }

    /// <summary>A PayPal account shows PayPal and no digits, because its account is an e-mail address.</summary>
    [Fact]
    public void PayPal_ShowsItsNameAndNoDigits()
    {
        var mandate = new MollieMandate(
            "mdt_paypal01", "valid", "paypal", null, null, null, "payer@example.test");

        Assert.Equal("PayPal", mandate.Brand);
        Assert.Null(mandate.Last4);
    }

    /// <summary>A method the plugin does not know shows nothing.</summary>
    [Fact]
    public void UnknownMethod_ShowsNothing()
    {
        var mandate = new MollieMandate("mdt_other001", "valid", "bitcoin", "X", "1234", null, "abc12345");

        Assert.Null(mandate.Brand);
        Assert.Null(mandate.Last4);
    }

    /// <summary>The kind follows the method word, and a word the plugin does not know reads as a card.</summary>
    /// <param name="method">The method word.</param>
    /// <param name="expected">The kind.</param>
    [Theory]
    [InlineData("creditcard", SavedMethodKind.Card)]
    [InlineData("directdebit", SavedMethodKind.Mandate)]
    [InlineData("paypal", SavedMethodKind.Wallet)]
    [InlineData("bitcoin", SavedMethodKind.Card)]
    [InlineData(null, SavedMethodKind.Card)]
    public void Kind_FollowsTheMethodWord(string? method, SavedMethodKind expected)
    {
        var mandate = new MollieMandate("mdt_kind0001", "valid", method, null, null, null, null);

        Assert.Equal(expected, mandate.Kind);
    }

    /// <summary>An answer is for the mandate asked about only when it carries exactly that id.</summary>
    [Fact]
    public void IsFor_MatchesTheIdExactly()
    {
        var mandate = Card();

        Assert.True(mandate.IsFor("mdt_card0001"));
        Assert.False(mandate.IsFor("MDT_CARD0001"));
        Assert.False(mandate.IsFor("mdt_other"));
    }
}
