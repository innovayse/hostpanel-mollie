using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// Refunds as the host calls them: a paid payment is refunded in its own currency, the host's refund id makes a retry
/// safe, and a refund that did not happen is never reported as done.
/// </summary>
public class MollieRefundTests
{
    /// <summary>The refund id the host stored before the first call.</summary>
    private const string HostRefundId = "9f2c1a7e5b3d4c0f8a6e";

    /// <summary>Sets up a paid payment and an empty refund list on a harness.</summary>
    /// <param name="harness">The harness.</param>
    private static void GivenAPaidPayment(GatewayHarness harness)
    {
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK, MollieSamples.RefundList());
    }

    /// <summary>A refund goes to the payment in its currency, with the host id as metadata and as the idempotency key,
    /// and answers the refund id.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefundsAPaidPayment()
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created,
            MollieSamples.Refund("queued", HostRefundId));

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 0),
            CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
        var sent = harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Contains("\"currency\":\"EUR\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"4.00\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"refundId\":\"" + HostRefundId + "\"", sent.Body, StringComparison.Ordinal);
        Assert.StartsWith("hostpanel-refund-", sent.Headers["Idempotency-Key"], StringComparison.Ordinal);
    }

    /// <summary>A retry finds the refund already made under the same host id and answers its reference without
    /// refunding again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARetryAnswersTheEarlierRefundWithoutRefundingAgain()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("refunded", HostRefundId)));

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 400),
            CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A refund of another host id is not taken for the retry of this one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnotherHostIdIsANewRefund()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("refunded", "another-id", "re_other")));
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created,
            MollieSamples.Refund("queued", HostRefundId));

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 0),
            CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>An earlier refund under the same id that failed does not count as done, so the refund is made
    /// again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnEarlierFailedRefundIsNotTheAnswer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("failed", HostRefundId, "re_failed")));
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created,
            MollieSamples.Refund("queued", HostRefundId));

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 0),
            CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
    }

    /// <summary>Two refunds of the same amount with different host ids send different idempotency keys.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_GivesAnotherRefundAnotherKey()
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created, MollieSamples.Refund("queued"));

        await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, "a", AlreadyRefundedMinor: 0), CancellationToken.None);
        await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, "b", AlreadyRefundedMinor: 0), CancellationToken.None);

        var keys = harness.Handler.Requests.Where(
            r => r.Method == HttpMethod.Post).Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(2, keys.Distinct().Count());
    }

    /// <summary>The overload without a refund id sends a fresh key each call and does not list refunds.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithoutARefundIdUsesAFreshKeyEachCall()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created, MollieSamples.Refund("queued"));

        await harness.Gateway.RefundAsync(MollieSamples.PaymentId, 400, CancellationToken.None);
        await harness.Gateway.RefundAsync(MollieSamples.PaymentId, 400, CancellationToken.None);

        var keys = harness.Handler.Requests.Where(
            r => r.Method == HttpMethod.Post).Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(2, keys.Distinct().Count());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MollieSamples.RefundsPath));
        Assert.DoesNotContain(
            "refundId", harness.Handler.Requests.First(r => r.Method == HttpMethod.Post).Body,
            StringComparison.Ordinal);
    }

    /// <summary>A payment that is not paid is refused here, and no refund call is made.</summary>
    /// <param name="status">The Mollie status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("open")]
    [InlineData("authorized")]
    [InlineData("canceled")]
    public async Task RefundAsync_RefusesAPaymentThatIsNotPaid(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment(status));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 100, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>A refund Mollie reports as failed or cancelled is raised, never answered as a reference.</summary>
    /// <param name="status">The refund status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("failed")]
    [InlineData("canceled")]
    [InlineData("something_new")]
    public async Task RefundAsync_RaisesWhenTheRefundDidNotHappen(string status)
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created, MollieSamples.Refund(status));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 100, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));
    }

    /// <summary>A refund Mollie refuses (for instance beyond the paid amount) is raised and reveals neither the key nor
    /// the free text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesARefusalWithoutLeaking()
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.UnprocessableEntity,
            MollieSamples.Error(422, "Unprocessable Entity"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 99999, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Equal(422, ex.HttpStatus);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An amount that is not above zero and a blank order id are refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesBadArgumentsBeforeAnyCall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(MollieSamples.PaymentId, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(" ", 100, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 100, " ", AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A payment in a currency the plugin does not settle in is refused with a message of its own, apart from
    /// the not-paid one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAPaymentInAnUnknownCurrencyWithItsOwnMessage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", "10.50", "AMD"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 100, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Contains("currency", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not paid", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>When the refund list has more pages and the host id is not on the first, the refund fails closed
    /// instead of risking a second one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_FailsClosedWhenTheRefundListHasMorePages()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundListWithNextPage(MollieSamples.Refund("refunded", "another-id", "re_other")));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }

    /// <summary>When the refund list has more pages but the host id is on the first, the earlier refund is the
    /// answer.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_FindsTheEarlierRefundOnAPageThatHasMore()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundListWithNextPage(MollieSamples.Refund("refunded", HostRefundId)));

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, HostRefundId, AlreadyRefundedMinor: 400),
            CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, reference);
    }

    /// <summary>An answer for another payment than the one asked about is refused, and no refund call is
    /// made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnAnswerForAnotherPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", id: "tr_OtherPayment"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 100, HostRefundId, AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.RefundsPath));
    }
}
