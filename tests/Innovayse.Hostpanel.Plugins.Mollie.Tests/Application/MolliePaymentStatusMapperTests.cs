using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// The one place a Mollie payment becomes a status for the host: paid only for a payment that checks out, declined only
/// for a state Mollie reports itself, and pending for everything else.
/// </summary>
public sealed class MolliePaymentStatusMapperTests
{
    /// <summary>The payment id every test asks about.</summary>
    private const string RequestedId = "tr_7UhSN1zuXS";

    /// <summary>Builds a payment as Mollie reports it.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="id">The id the answer carries.</param>
    /// <param name="currency">The alphabetic currency code, or <see langword="null"/> for none.</param>
    /// <param name="value">The amount as decimal text, or <see langword="null"/> for none.</param>
    /// <returns>The payment.</returns>
    private static MolliePayment Payment(
        string? status, string id = RequestedId, string? currency = "EUR", string? value = "10.50")
    {
        return new MolliePayment(id, status, null, currency, value, false);
    }

    /// <summary>Maps a payment the way the gateway does.</summary>
    /// <param name="payment">The payment.</param>
    /// <returns>The status.</returns>
    private static GatewayPaymentStatus Map(MolliePayment payment)
    {
        return MolliePaymentStatusMapper.Map(payment, RequestedId, NullLogger.Instance);
    }

    /// <summary>A paid payment that checks out is paid with its id, exact amount and currency.</summary>
    [Fact]
    public void Map_PaidPaymentThatChecksOut_IsPaid()
    {
        var status = Map(Payment("paid"));

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(RequestedId, status.TransactionId);
        Assert.Equal("paid", status.RawStatus);
        Assert.Equal(1050, status.AmountMinor);
        Assert.Equal("978", status.Currency);
    }

    /// <summary>Builds a paid payment with an amount charged back.</summary>
    /// <param name="value">The amount charged back as decimal text.</param>
    /// <param name="currency">The currency of that amount.</param>
    /// <returns>The payment.</returns>
    private static MolliePayment ChargedBack(string value, string currency = "EUR")
    {
        return Payment("paid") with { ChargedBackValue = value, ChargedBackCurrencyCode = currency };
    }

    /// <summary>A payment charged back for all of it is reversed, so the host reopens the invoice.</summary>
    [Fact]
    public void Map_FullyChargedBackPayment_IsReversed()
    {
        var status = Map(ChargedBack("10.50"));

        Assert.Equal(GatewayPaymentState.Reversed, status.State);
        Assert.Null(status.TransactionId);
        Assert.Equal("chargeback", status.RawStatus);
    }

    /// <summary>A payment charged back for a part stays paid, because the state has no partial form.</summary>
    [Fact]
    public void Map_PartlyChargedBackPayment_StaysPaid()
    {
        var status = Map(ChargedBack("2.00"));

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(1050, status.AmountMinor);
    }

    /// <summary>An amount charged back that cannot be read, or is in another currency, credits nothing.</summary>
    /// <param name="value">The amount charged back.</param>
    /// <param name="currency">Its currency.</param>
    [Theory]
    [InlineData("10.505", "EUR")]
    [InlineData("abc", "EUR")]
    [InlineData("0.00", "EUR")]
    [InlineData("10.50", "USD")]
    public void Map_ChargedBackAmountThatDoesNotReadOrMatch_IsPending(string value, string currency)
    {
        var status = Map(ChargedBack(value, currency));

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>A payment that is not paid is not reversed whatever its charged back amount says.</summary>
    [Fact]
    public void Map_ChargedBackAmountOnAnUnpaidPayment_IsNotReversed()
    {
        var status = Map(Payment("open") with { ChargedBackValue = "10.50", ChargedBackCurrencyCode = "EUR" });

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>A paid payment whose id, currency or amount does not check out credits nothing.</summary>
    /// <param name="id">The id of the answer.</param>
    /// <param name="currency">The currency of the answer.</param>
    /// <param name="value">The amount of the answer.</param>
    [Theory]
    [InlineData("tr_other", "EUR", "10.50")]
    [InlineData(RequestedId, "XXX", "10.50")]
    [InlineData(RequestedId, null, "10.50")]
    [InlineData(RequestedId, "EUR", null)]
    [InlineData(RequestedId, "EUR", "10.505")]
    [InlineData(RequestedId, "EUR", "ten")]
    public void Map_PaidPaymentThatDoesNotCheckOut_IsPending(string id, string? currency, string? value)
    {
        var status = Map(Payment("paid", id, currency, value));

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Equal("paid", status.RawStatus);
    }

    /// <summary>An expired, cancelled or failed payment is declined, without a transaction.</summary>
    /// <param name="word">The status word.</param>
    [Theory]
    [InlineData("expired")]
    [InlineData("canceled")]
    [InlineData("failed")]
    [InlineData("FAILED")]
    public void Map_FinishedUnpaidPayment_IsDeclined(string word)
    {
        var status = Map(Payment(word));

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>A payment Mollie has not finished, or one with a status the plugin does not know, is pending.</summary>
    /// <param name="word">The status word, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("open")]
    [InlineData("pending")]
    [InlineData("authorized")]
    [InlineData("refunded")]
    [InlineData("paid,open")]
    [InlineData("8")]
    [InlineData("")]
    [InlineData(null)]
    public void Map_UnfinishedOrUnknownPayment_IsPending(string? word)
    {
        var status = Map(Payment(word));

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Equal(word, status.RawStatus);
    }
}
