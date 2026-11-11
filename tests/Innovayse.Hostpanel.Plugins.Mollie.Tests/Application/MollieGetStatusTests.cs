using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>Reading a payment's state: how each Mollie status maps to the host's states, and what is reported when paid.</summary>
public class MollieGetStatusTests
{
    /// <summary>A paid payment is paid, with the payment id as transaction, the amount in minor units and the numeric currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAPaidPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(MollieSamples.PaymentId, status.TransactionId);
        Assert.Equal(1050, status.AmountMinor);
        Assert.Equal("978", status.Currency);
        Assert.Equal("paid", status.RawStatus);
    }

    /// <summary>A payment in a currency without decimals is reported in whole units.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsTheAmountOfAZeroDecimalCurrency()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid", "1050", "JPY"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(1050, status.AmountMinor);
        Assert.Equal("392", status.Currency);
    }

    /// <summary>Everything Mollie has not finished is pending, and carries no transaction.</summary>
    /// <param name="raw">The Mollie status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("open")]
    [InlineData("pending")]
    [InlineData("authorized")]
    [InlineData("something_new")]
    public async Task GetStatusAsync_ReportsAnUnfinishedPaymentAsPending(string raw)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>An expired, cancelled or failed payment is declined.</summary>
    /// <param name="raw">The Mollie status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("expired")]
    [InlineData("canceled")]
    [InlineData("failed")]
    public async Task GetStatusAsync_ReportsAFinishedUnpaidPaymentAsDeclined(string raw)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Null(status.TransactionId);
    }

    /// <summary>A payment Mollie does not know is declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAnUnknownPaymentAsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
    }

    /// <summary>An outage is raised, not read as a state, so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnOutage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.ServiceUnavailable, "down");

        var ex = await Assert.ThrowsAsync<MollieApiException>(() => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(503, ex.HttpStatus);
    }

    /// <summary>A blank order id is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RefusesABlankId()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.GetStatusAsync(" ", CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
