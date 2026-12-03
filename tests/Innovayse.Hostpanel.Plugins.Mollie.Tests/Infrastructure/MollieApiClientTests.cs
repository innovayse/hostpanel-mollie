using System.Net;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Infrastructure;

/// <summary>The low-level client: authentication, the bodies it sends, parsing of answers and what failures
/// reveal.</summary>
public class MollieApiClientTests
{
    /// <summary>Builds a client against a fake Mollie.</summary>
    /// <param name="handler">The fake Mollie.</param>
    /// <returns>The client.</returns>
    private static MollieApiClient CreateClient(FakeHttpMessageHandler handler)
    {
        return new MollieApiClient(
            new HttpClient(handler),
            new PluginHttp(TimeProvider.System),
            GatewayHarness.TestApiKey,
            NullLogger.Instance);
    }

    /// <summary>Every call carries the API key as a bearer token and asks for JSON.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_AuthenticatesWithTheApiKey()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open"));

        await CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("api.mollie.com", request.Host);
        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, request.Headers["Authorization"]);
        Assert.Contains("application/json", request.Headers["Accept"], StringComparison.Ordinal);
    }

    /// <summary>The amount charged back is read when Mollie names it and is absent otherwise.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_ReadsTheAmountChargedBack()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", chargedBack: "3.00"));

        var payment = await CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal("3.00", payment.ChargedBackValue);
        Assert.Equal("EUR", payment.ChargedBackCurrencyCode);

        var plainHandler = new FakeHttpMessageHandler();
        plainHandler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        var plain = await CreateClient(plainHandler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Null(plain.ChargedBackValue);
    }

    /// <summary>One refund is read from the path of the payment and the refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetRefundAsync_ReadsOneRefund()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath + "/" + MollieSamples.RefundId,
            HttpStatusCode.OK,
            MollieSamples.Refund("processing", "host-1"));

        var refund = await CreateClient(handler).GetRefundAsync(
            MollieSamples.PaymentId, MollieSamples.RefundId, CancellationToken.None);

        Assert.Equal(MollieSamples.RefundId, refund.Id);
        Assert.Equal("processing", refund.Status);
        Assert.Equal("host-1", refund.HostRefundId);
    }

    /// <summary>A payment answer is read into the plugin's own payment, with the checkout link and the
    /// amount.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_ReadsThePayment()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("open", cancelable: true));

        var payment = await CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(MollieSamples.PaymentId, payment.Id);
        Assert.Equal("open", payment.Status);
        Assert.Equal(MollieSamples.CheckoutUrl, payment.CheckoutUrl);
        Assert.Equal("EUR", payment.CurrencyCode);
        Assert.Equal("10.50", payment.Value);
        Assert.True(payment.IsCancelable);
    }

    /// <summary>A payment id is escaped, so it can never change the path of the call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_EscapesThePaymentId()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, "/v2/payments/tr_a%2Fb", HttpStatusCode.OK, MollieSamples.Payment("open"));

        await CreateClient(handler).GetPaymentAsync("tr_a/b", CancellationToken.None);

        Assert.Equal("/v2/payments/tr_a%2Fb", Assert.Single(handler.Requests).Path);
    }

    /// <summary>The create call sends the amount as decimal text, the redirect, the locale and the idempotency
    /// key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsThePaymentAndTheIdempotencyKey()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));
        var instruction = new PaymentInstruction("INV-1", 1050, "https://shop.example.test/back", "Invoice 1", "nl");

        var payment = await CreateClient(handler).CreatePaymentAsync(
            instruction, MollieCurrencies.FromAlpha("EUR")!, null, "key-1", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("key-1", request.Headers["Idempotency-Key"]);
        Assert.Contains("\"currency\":\"EUR\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"10.50\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"description\":\"Invoice 1\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"redirectUrl\":\"https://shop.example.test/back\"", request.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("webhookUrl", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"locale\":\"nl_NL\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"orderNumber\":\"INV-1\"", request.Body, StringComparison.Ordinal);
        Assert.Equal(MollieSamples.PaymentId, payment.Id);
    }

    /// <summary>Without a description the order number stands in, since Mollie requires one; without a known language
    /// no locale is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_LeavesOutWhatIsNotSet()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));
        var instruction = new PaymentInstruction("INV-1", 1050, "https://shop.example.test/back", null, "hy");

        await CreateClient(handler).CreatePaymentAsync(
            instruction, MollieCurrencies.FromAlpha("EUR")!, null, "key-1", CancellationToken.None);

        var body = Assert.Single(handler.Requests).Body;
        Assert.Contains("\"description\":\"INV-1\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("locale", body, StringComparison.Ordinal);
    }

    /// <summary>The cancel call is a DELETE of the payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_DeletesThePayment()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Delete, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("canceled"));

        var payment = await CreateClient(handler).CancelPaymentAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal("canceled", payment.Status);
        Assert.Equal(1, handler.Count(HttpMethod.Delete, MollieSamples.PaymentPath));
    }

    /// <summary>The refund call sends the amount, the host refund id in the metadata and the idempotency key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_SendsTheAmountTheMetadataAndTheKey()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created,
            MollieSamples.Refund("queued", "host-1"));

        var refund = await CreateClient(handler).CreateRefundAsync(
            MollieSamples.PaymentId, MollieCurrencies.FromAlpha(
                "EUR")!, 400, "host-1", "key-r", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("key-r", request.Headers["Idempotency-Key"]);
        Assert.Contains("\"value\":\"4.00\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"refundId\":\"host-1\"", request.Body, StringComparison.Ordinal);
        Assert.Equal(MollieSamples.RefundId, refund.Id);
        Assert.Equal("host-1", refund.HostRefundId);
    }

    /// <summary>The refund list is read with its metadata; a refund whose metadata is not an object has no host refund
    /// id.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListRefundsAsync_ReadsTheRefundsAndTheirHostIds()
    {
        var handler = new FakeHttpMessageHandler();
        var odd = "{\"id\":\"re_odd\",\"status\":\"refunded\",\"metadata\":\"free text\"}";
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.RefundsPath,
            HttpStatusCode.OK,
            MollieSamples.RefundList(MollieSamples.Refund("refunded", "host-1"), odd));

        var page = await CreateClient(handler).ListRefundsAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(2, page.Refunds.Count);
        Assert.Equal("host-1", page.Refunds[0].HostRefundId);
        Assert.Null(page.Refunds[1].HostRefundId);
        Assert.False(page.HasMore);
        Assert.Contains("limit=250", handler.Requests.Single().Query, StringComparison.Ordinal);
    }

    /// <summary>An answer without refunds is an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListRefundsAsync_ReturnsEmptyWhenThereAreNone()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK,
            "{\"count\":0,\"_embedded\":{\"refunds\":[]}}");

        var page = await CreateClient(handler).ListRefundsAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Empty(page.Refunds);
        Assert.False(page.HasMore);
    }

    /// <summary>A refund list with a next page link says there are more refunds than the page holds.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListRefundsAsync_ReportsThatMoreRefundsExist()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK,
            MollieSamples.RefundListWithNextPage(MollieSamples.Refund("refunded")));

        var page = await CreateClient(handler).ListRefundsAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.True(page.HasMore);
    }

    /// <summary>A refusal is raised with the status and the title, and neither the key nor the free-text detail appears
    /// in it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_ReportsARefusalWithoutTheKeyOrTheDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.Unauthorized,
            MollieSamples.Error(401, "Unauthorized Request"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(401, ex.HttpStatus);
        Assert.Equal("Unauthorized Request", ex.Title);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An error page that is not JSON still raises the failure with the status alone.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_RaisesOnAnErrorPageThatIsNotJson()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(502, ex.HttpStatus);
        Assert.Null(ex.Title);
    }

    /// <summary>A success answer that is not the promised JSON is a failure, not an empty payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_RaisesOnABodyThatIsNotJson()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, "not json");

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(MollieApiException.TransportFailure, ex.HttpStatus);
    }

    /// <summary>A dropped connection is a transport failure that keeps neither the address nor the cause.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_ReportsABrokenConnectionAsATransportFailure()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Fail(
            HttpMethod.Get, MollieSamples.PaymentPath, new HttpRequestException("connect to api.mollie.com refused"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(MollieApiException.TransportFailure, ex.HttpStatus);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("api.mollie.com", ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An answer larger than the size limit is refused as a transport failure, not read into memory.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_RefusesABodyOverTheLimit()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, new string('a', 1024 * 1024 + 1));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).GetPaymentAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Equal(MollieApiException.TransportFailure, ex.HttpStatus);
    }

    /// <summary>The client of the host transport does not follow a redirect.</summary>
    /// <returns>A task that completes when the check has run.</returns>
    [Fact]
    public async Task HttpClient_DoesNotFollowARedirect()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    /// <summary>A client cannot be built without a key.</summary>
    [Fact]
    public void Constructor_RefusesABlankKey()
    {
        Assert.Throws<ArgumentException>(() => new MollieApiClient(
            new HttpClient(new FakeHttpMessageHandler()),
            new PluginHttp(TimeProvider.System),
            " ",
            NullLogger.Instance));
    }
}
