using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// The amount of a refund is checked against what Mollie says can still be refunded of the payment before anything is
/// sent, so an over-refund is refused here and not left for Mollie to refuse.
/// </summary>
public sealed class MollieRefundAmountTests
{
    /// <summary>The refund id the host stored before the first call.</summary>
    private const string HostRefundId = "9f2c1a7e5b3d4c0f8a6e";

    /// <summary>Sets up a paid payment of 10.50 euros with a given remaining amount and an empty refund list.</summary>
    /// <param name="remaining">The remaining refundable amount, or <see langword="null"/> to leave it out.</param>
    /// <param name="remainingCurrency">The currency of the remaining amount.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness GivenAPaidPayment(string? remaining, string remainingCurrency = "EUR")
    {
        var harness = new GatewayHarness();
        var payment = MollieSamples.Payment("paid", remaining: remaining).Replace(
            "\"amountRemaining\":{\"currency\":\"EUR\"",
            "\"amountRemaining\":{\"currency\":\"" + remainingCurrency + "\"",
            StringComparison.Ordinal);
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, payment);
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK, MollieSamples.RefundList());
        return harness;
    }

    /// <summary>Asks for a refund of an amount under the sample refund id.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The reference of the refund.</returns>
    private static Task<string> RefundAsync(GatewayHarness harness, long amountMinor)
    {
        return harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, amountMinor, HostRefundId, 0), CancellationToken.None);
    }

    /// <summary>A refund of more than the remaining amount is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_MoreThanTheRemainingAmount_IsRefusedBeforeASend()
    {
        var harness = GivenAPaidPayment("4.00");

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness, 401));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A refund of exactly the remaining amount is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ExactlyTheRemainingAmount_IsSent()
    {
        var harness = GivenAPaidPayment("4.00");
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.RefundsPath,
            HttpStatusCode.Created,
            MollieSamples.Refund("queued", HostRefundId));

        var reference = await RefundAsync(harness, 400);

        Assert.Equal(MollieSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A payment that does not say how much can still be refunded fails closed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_PaymentWithoutARemainingAmount_IsRefused()
    {
        var harness = GivenAPaidPayment(null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness, 100));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A remaining amount in another currency than the payment is not trusted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RemainingAmountInAnotherCurrency_IsRefused()
    {
        var harness = GivenAPaidPayment("10.50", "USD");

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness, 100));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>
    /// A retry of a refund that emptied the payment finds its earlier refund first, so nothing is refused and nothing
    /// is sent again.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RetryOfARefundThatEmptiedThePayment_AnswersTheEarlierRefund()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment("paid", remaining: "0.00"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("queued", HostRefundId)));

        var reference = await RefundAsync(harness, 1050);

        Assert.Equal(MollieSamples.RefundId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }
}
