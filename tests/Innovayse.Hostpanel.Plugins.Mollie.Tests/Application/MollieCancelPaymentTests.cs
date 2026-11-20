using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>Cancelling a payment that is not settled: the three outcomes the host understands, and that a fault is
/// raised.</summary>
public class MollieCancelPaymentTests
{
    /// <summary>A payment Mollie says is cancelable is cancelled with a DELETE.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_CancelsACancelablePayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(
            HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("canceled"));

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
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("canceled"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A payment Mollie does not allow to cancel (a paid one) is a result, not an exception, and nothing is
    /// deleted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableForAPaymentThatCannotBe()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", cancelable: false));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A payment that settles between the read and the delete is refused by Mollie with 422 and answers not
    /// cancellable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableWhenMollieRefusesTheDelete()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(
            HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.UnprocessableEntity,
            MollieSamples.Error(422, "Unprocessable Entity"));

        var result = await harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
    }

    /// <summary>A payment Mollie does not know holds nothing to cancel.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnswersNotCancellableForAnUnknownPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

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
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.ServiceUnavailable, "down");

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));
    }

    /// <summary>An answer for another payment than the one asked about is refused, and nothing is deleted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_RefusesAnAnswerForAnotherPayment()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true, id: "tr_OtherPayment"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A blank order id is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_RefusesABlankId()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CancelPaymentAsync("", CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refusal that is not a missing payment (bad key, forbidden, rejected, rate limited) on the read is
    /// raised, never answered as not cancellable.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(422)]
    [InlineData(429)]
    public async Task CancelPaymentAsync_RaisesARefusalOnTheReadInsteadOfAnswering(int status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, (HttpStatusCode)status, MollieSamples.Error(status, "Refused"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(status, ex.HttpStatus);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>A refusal of the delete other than 422 (bad key, forbidden, rate limited) is raised, not answered as
    /// not cancellable.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    public async Task CancelPaymentAsync_RaisesARefusalOnTheDelete(int status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true));
        harness.Handler.Reply(
            HttpMethod.Delete, MollieSamples.PaymentPath, (HttpStatusCode)status,
            MollieSamples.Error(status, "Refused"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(status, ex.HttpStatus);
    }

    /// <summary>When the look under the other mode's key is itself refused (bad key, rate limit, outage), that is
    /// raised: the question was not answered, so the payment is not reported as not cancellable.</summary>
    /// <param name="status">The HTTP status of the answer under the other key.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task CancelPaymentAsync_RaisesWhenTheOtherModeLookupIsRefused(int status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"),
            GatewayHarness.TestApiKey);
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, (HttpStatusCode)status, MollieSamples.Error(status, "Refused"),
            GatewayHarness.LiveApiKey);

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(status, ex.HttpStatus);
    }

    /// <summary>A payment unknown under the key of the mode but known under the key of the other mode is a mode
    /// mismatch, raised with a clear message that holds no key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_RaisesAModeMismatchWhenThePaymentIsInTheOtherMode()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"),
            GatewayHarness.TestApiKey);
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true), GatewayHarness.LiveApiKey);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Contains("live mode", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveApiKey, ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }
}
