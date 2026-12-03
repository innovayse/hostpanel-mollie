using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// Refunds that Mollie finishes later: starting one reports where it stands, a pending one is read again until it is
/// done, and a refund that did not happen is never reported as completed.
/// </summary>
public sealed class MollieRefundStateTests
{
    /// <summary>The refund id the host stored before the first call.</summary>
    private const string HostRefundId = "9f2c1a7e5b3d4c0f8a6e";

    /// <summary>The path of the sample refund.</summary>
    private const string RefundPath = MollieSamples.RefundsPath + "/" + MollieSamples.RefundId;

    /// <summary>The instruction of a refund of four euros.</summary>
    private static readonly RefundInstruction Instruction =
        new(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 0);

    /// <summary>Builds a harness with a paid payment and no earlier refund.</summary>
    /// <returns>The harness.</returns>
    private static GatewayHarness WithAPaidPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK, MollieSamples.RefundList());
        return harness;
    }

    /// <summary>A refund Mollie has queued, accepted or is processing is pending, and one paid out is
    /// completed.</summary>
    /// <param name="raw">The refund status Mollie answers.</param>
    /// <param name="expected">The state the host is told.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("queued", PaymentRefundState.Pending)]
    [InlineData("pending", PaymentRefundState.Pending)]
    [InlineData("processing", PaymentRefundState.Pending)]
    [InlineData("refunded", PaymentRefundState.Completed)]
    public async Task StartRefundAsync_ReportsWhereTheRefundStands(string raw, PaymentRefundState expected)
    {
        var harness = WithAPaidPayment();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.RefundsPath,
            HttpStatusCode.Created,
            MollieSamples.Refund(raw, HostRefundId));

        var result = await harness.Gateway.StartRefundAsync(Instruction, CancellationToken.None);

        Assert.Equal(expected, result.State);
        Assert.Equal(MollieSamples.RefundId, result.GatewayReference);
        Assert.Null(result.ClaimUrl);
    }

    /// <summary>A retry that finds the refund already made answers its state without refunding again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_ARetryAnswersTheEarlierRefundsState()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("processing", HostRefundId)));

        var result = await harness.Gateway.StartRefundAsync(Instruction, CancellationToken.None);

        Assert.Equal(PaymentRefundState.Pending, result.State);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A refund that Mollie does not accept is raised, never reported as pending or completed.</summary>
    /// <param name="raw">The refund status Mollie answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("failed")]
    [InlineData("canceled")]
    [InlineData("something_new")]
    public async Task StartRefundAsync_ARefundThatIsNotAccepted_IsRaised(string raw)
    {
        var harness = WithAPaidPayment();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.RefundsPath,
            HttpStatusCode.Created,
            MollieSamples.Refund(raw, HostRefundId));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.StartRefundAsync(Instruction, CancellationToken.None));
    }

    /// <summary>A refund in a currency other than the payment's is refused before anything is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_CurrencyOtherThanThePayments_IsRefusedBeforeARefund()
    {
        var harness = WithAPaidPayment();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.StartRefundAsync(Instruction with { Currency = "840" }, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A refund in the currency of the payment goes through, as does one from an older host that names no
    /// currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_CurrencyOfThePayment_IsRefunded()
    {
        var harness = WithAPaidPayment();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.RefundsPath,
            HttpStatusCode.Created,
            MollieSamples.Refund("queued", HostRefundId));

        var result = await harness.Gateway.StartRefundAsync(
            Instruction with { Currency = "978" }, CancellationToken.None);

        Assert.Equal(PaymentRefundState.Pending, result.State);
    }

    /// <summary>The older refund overload answers the reference of the refund that was started.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnswersTheReferenceOfTheStartedRefund()
    {
        var harness = WithAPaidPayment();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.RefundsPath,
            HttpStatusCode.Created,
            MollieSamples.Refund("processing", HostRefundId));

        var reference = await harness.Gateway.RefundAsync(Instruction, CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
    }

    /// <summary>A read of a refund maps each Mollie status to the state the host keeps asking about.</summary>
    /// <param name="raw">The refund status Mollie answers.</param>
    /// <param name="expected">The state the host is told.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("queued", PaymentRefundState.Pending)]
    [InlineData("pending", PaymentRefundState.Pending)]
    [InlineData("processing", PaymentRefundState.Pending)]
    [InlineData("refunded", PaymentRefundState.Completed)]
    [InlineData("failed", PaymentRefundState.Failed)]
    [InlineData("canceled", PaymentRefundState.Failed)]
    public async Task GetRefundStateAsync_MapsTheStatus(string raw, PaymentRefundState expected)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, RefundPath, HttpStatusCode.OK, MollieSamples.Refund(raw));

        var result = await harness.Gateway.GetRefundStateAsync(
            Instruction, MollieSamples.RefundId, CancellationToken.None);

        Assert.Equal(expected, result.State);
        Assert.Equal(MollieSamples.RefundId, result.GatewayReference);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>A status the plugin does not know is raised, since the state is not known.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetRefundStateAsync_UnknownStatus_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, RefundPath, HttpStatusCode.OK, MollieSamples.Refund("something_new"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetRefundStateAsync(Instruction, MollieSamples.RefundId, CancellationToken.None));
    }

    /// <summary>An answer for another refund is never taken for the one asked about.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetRefundStateAsync_AnswerForAnotherRefund_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, RefundPath, HttpStatusCode.OK, MollieSamples.Refund("refunded", id: "re_other"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetRefundStateAsync(Instruction, MollieSamples.RefundId, CancellationToken.None));
    }

    /// <summary>A reference that is not a Mollie refund id never reaches a path.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetRefundStateAsync_ReferenceThatIsNotARefundId_IsRefusedBeforeACall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.GetRefundStateAsync(Instruction, "../payments", CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refusal by Mollie is raised without its text, so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetRefundStateAsync_MollieRefusal_IsRaisedWithoutItsText()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, RefundPath, HttpStatusCode.ServiceUnavailable, MollieSamples.Error(503, "Unavailable"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetRefundStateAsync(Instruction, MollieSamples.RefundId, CancellationToken.None));

        Assert.Equal(503, ex.HttpStatus);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
    }
}
