using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>Cancelling a payment that is not settled: the three outcomes the host understands, and that a fault is raised.</summary>
public class MollieCancelPaymentTests
{
    /// <summary>A payment Mollie says is cancelable is cancelled with a DELETE.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_CancelsACancelablePayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("canceled"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.Cancelled, result.Outcome);
        Assert.Equal(MollieSamples.PaymentId, result.GatewayReference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A payment already cancelled answers that, and nothing is deleted again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersAlreadyCancelledWithoutDeleting()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("canceled"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A payment Mollie does not allow to cancel (a paid one) is a result, not an exception, and nothing is deleted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableForAPaymentThatCannotBe()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid", cancelable: false));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A payment that settles between the read and the delete is refused by Mollie with 422 and answers not cancellable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableWhenMollieRefusesTheDelete()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.UnprocessableEntity, MollieSamples.Error(422, "Unprocessable Entity"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
    }

    /// <summary>A payment Mollie does not know holds nothing to cancel.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableForAnUnknownPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Null(result.GatewayReference);
    }

    /// <summary>An outcome that is unknown, such as Mollie being down, is raised so the host retries.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_RaisesWhenTheOutcomeIsUnknown()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.ServiceUnavailable, "down");

        await Assert.ThrowsAsync<MollieApiException>(() => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));
    }

    /// <summary>A blank order id is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_RefusesABlankId()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.CancelPaymentAsync("", CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
