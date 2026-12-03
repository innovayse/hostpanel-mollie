using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>Reading a payment's state: how each Mollie status maps to the host's states, and what is reported when
/// paid.</summary>
public class MollieGetStatusTests
{
    /// <summary>A paid payment is paid, with the payment id as transaction, the amount in minor units and the numeric
    /// currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAPaidPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(MollieSamples.PaymentId, status.TransactionId);
        Assert.Equal(1050, status.AmountMinor);
        Assert.Equal("978", status.Currency);
        Assert.Equal("paid", status.RawStatus);
    }

    /// <summary>A payment Mollie says was charged back for all of it is reversed, and carries no transaction.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAFullyChargedBackPaymentAsReversed()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment("paid", chargedBack: "10.50"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Reversed, status.State);
        Assert.Null(status.TransactionId);
        Assert.Equal("chargeback", status.RawStatus);
    }

    /// <summary>A payment in a currency without decimals is reported in whole units.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsTheAmountOfAZeroDecimalCurrency()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid", "1050", "JPY"));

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

    /// <summary>
    /// A payment Mollie does not know is raised, never read as declined: a key of another profile or organisation reads
    /// the same way, and a decline is only ever a state Mollie reports itself.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnUnknownPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(404, ex.HttpStatus);
    }

    /// <summary>An outage is raised, not read as a state, so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnOutage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.ServiceUnavailable, "down");

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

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

    /// <summary>A payment that says paid but does not check out is pending, never paid: another payment id, no amount,
    /// an unknown currency, an unreadable value or a value with too many decimals.</summary>
    /// <param name="id">The payment id the answer carries.</param>
    /// <param name="value">The amount text, or <see langword="null"/> for no amount.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("tr_OtherPayment", "10.50", "EUR")]
    [InlineData(MollieSamples.PaymentId, null, "EUR")]
    [InlineData(MollieSamples.PaymentId, "10.50", "AMD")]
    [InlineData(MollieSamples.PaymentId, "ten", "EUR")]
    [InlineData(MollieSamples.PaymentId, "10.505", "EUR")]
    public async Task GetStatusAsync_ReportsAPaidAnswerThatDoesNotCheckOutAsPending(
        string id, string? value, string currency)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", value, currency, id: id));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
    }

    /// <summary>A refusal that is not a missing payment (bad key, forbidden, rejected, rate limited) is raised, never
    /// read as declined.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(422)]
    [InlineData(429)]
    public async Task GetStatusAsync_RaisesARefusalInsteadOfDeclining(int status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, (HttpStatusCode)status, MollieSamples.Error(status, "Refused"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(status, ex.HttpStatus);
    }

    /// <summary>A payment unknown under the key of the mode but known under the key of the other mode is a mode
    /// mismatch, raised with a clear message that holds no key.</summary>
    /// <param name="mode">The configured mode.</param>
    /// <param name="modeKey">The key of the configured mode.</param>
    /// <param name="otherKey">The key of the other mode.</param>
    /// <param name="otherMode">The name of the other mode.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", GatewayHarness.TestApiKey, GatewayHarness.LiveApiKey, "live")]
    [InlineData("live", GatewayHarness.LiveApiKey, GatewayHarness.TestApiKey, "test")]
    public async Task GetStatusAsync_RaisesAModeMismatchWhenThePaymentIsInTheOtherMode(
        string mode, string modeKey, string otherKey, string otherMode)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Mode] = mode });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"),
            modeKey);
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"), otherKey);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Contains(otherMode + " mode", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(modeKey, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(otherKey, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>When the look under the other mode's key is itself refused (bad key, rate limit, outage), that is
    /// raised: the question was not answered, so the payment is not declined.</summary>
    /// <param name="status">The HTTP status of the answer under the other key.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task GetStatusAsync_RaisesWhenTheOtherModeLookupIsRefused(int status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"),
            GatewayHarness.TestApiKey);
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, (HttpStatusCode)status, MollieSamples.Error(status, "Refused"),
            GatewayHarness.LiveApiKey);

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(status, ex.HttpStatus);
    }

    /// <summary>A payment unknown under both keys, or with no key saved for the other mode, is raised.</summary>
    /// <param name="otherKeyIsSaved">Whether the live key is saved.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetStatusAsync_RaisesAPaymentUnknownInEveryMode(bool otherKeyIsSaved)
    {
        var harness = new GatewayHarness(
            new Dictionary<string, string?>
            {
                [MollieConfigKeys.LiveApiKey] = otherKeyIsSaved ? GatewayHarness.LiveApiKey : null,
            });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(404, ex.HttpStatus);
        Assert.Equal(otherKeyIsSaved ? 2 : 1, harness.Handler.Requests.Count);
    }
}
