using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// What the plugin writes to its log: whatever happens, no line holds an API key, the free text of a Mollie error, the
/// payer's email or a mandate or customer detail. The failure bodies follow Mollie's error format,
/// https://docs.mollie.com/reference/handling-errors.
/// </summary>
public sealed class MollieLogRedactionTests
{
    /// <summary>The email of the payer a create call carries.</summary>
    private const string PayerEmail = "payer.secret@example.test";

    /// <summary>The card holder name the sample mandate carries.</summary>
    private const string CardHolder = "T. Payer";

    /// <summary>Everything that must never appear in a log line.</summary>
    private static readonly string[] Forbidden =
    [
        GatewayHarness.TestApiKey,
        GatewayHarness.LiveApiKey,
        "Bearer",
        MollieSamples.Detail,
        PayerEmail,
        CardHolder,
        MollieSamples.MandateId,
        MollieSamples.CustomerId,
    ];

    /// <summary>Checks that no recorded line holds a forbidden text.</summary>
    /// <param name="harness">The harness whose logger is checked.</param>
    private static void AssertNothingSensitiveLogged(GatewayHarness harness)
    {
        foreach (var line in harness.Logger.Lines)
        {
            foreach (var secret in Forbidden)
            {
                Assert.DoesNotContain(secret, line, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>Sets up a paid payment and an empty refund list.</summary>
    /// <param name="harness">The harness.</param>
    private static void GivenAPaidPayment(GatewayHarness harness)
    {
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.RefundsPath, HttpStatusCode.OK, MollieSamples.RefundList());
    }

    /// <summary>Starting a payment, with a payer email and a saved method, logs nothing sensitive, on success and on
    /// every kind of failure; the failures do write a line, so the check is not vacuous.</summary>
    /// <param name="status">The HTTP status Mollie answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task CreatePaymentAsync_LogsNothingSensitive(HttpStatusCode status)
    {
        var harness = new GatewayHarness();
        var body = status == HttpStatusCode.Created
            ? MollieSamples.Payment("open")
            : MollieSamples.Error((int)status, "Refused");
        harness.Handler.Reply(HttpMethod.Post, MollieSamples.PaymentsPath, status, body);
        var instruction = new PaymentInstruction(
            "INV-1", 1050, "https://shop.example.test/back", "Invoice 1", "en")
        {
            PayerEmail = PayerEmail,
            SavePaymentMethod = true,
            CustomerRef = MollieSamples.CustomerId,
        };

        try
        {
            await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);
        }
        catch (MollieApiException)
        {
            Assert.NotEmpty(harness.Logger.Lines);
        }

        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A broken connection while starting a payment logs the fault kind, not the key or the address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TransportFailure_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(
            HttpMethod.Post, MollieSamples.PaymentsPath, new HttpRequestException("connect to api.mollie.com refused"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CreatePaymentAsync(
                new PaymentInstruction("INV-1", 1050, "https://shop.example.test/back", "Invoice 1", "en"),
                CancellationToken.None));

        Assert.NotEmpty(harness.Logger.Lines);
        AssertNothingSensitiveLogged(harness);
        Assert.All(harness.Logger.Lines, l => Assert.DoesNotContain("api.mollie.com", l, StringComparison.Ordinal));
    }

    /// <summary>Reading a paid first payment with its mandate (card holder, customer) logs no mandate or customer
    /// detail, in either mode.</summary>
    /// <param name="mode">The mode the harness runs in.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test")]
    [InlineData("live")]
    public async Task GetStatusAsync_PaidFirstPayment_LogsNothingSensitive(string mode)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { ["mode"] = mode });
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment(
                "paid", sequenceType: "first", customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId));
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.NotNull(status.SavedMethod);
        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A paid answer that does not check out writes its warning without any sensitive text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_PaidAnswerThatDoesNotCheckOut_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK,
            MollieSamples.Payment("paid", id: "tr_otherpayment"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.NotEmpty(harness.Logger.Lines);
        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>Refusals and outages while reading a payment, and a failure reading its mandate, log nothing
    /// sensitive.</summary>
    /// <param name="status">The HTTP status Mollie answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetStatusAsync_Refusal_LogsNothingSensitive(HttpStatusCode status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, status, MollieSamples.Error((int)status, "Refused"));

        await Assert.ThrowsAnyAsync<Exception>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>An outage while reading the mandate of a paid first payment logs nothing sensitive.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_MandateOutage_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment(
                "paid", sequenceType: "first", customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId));
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.ServiceUnavailable,
            MollieSamples.Error(503, "Service Unavailable"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.NotEmpty(harness.Logger.Lines);
        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A broken connection while reading a payment logs nothing sensitive.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TransportFailure_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(
            HttpMethod.Get, MollieSamples.PaymentPath, new HttpRequestException("connect to api.mollie.com refused"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.NotEmpty(harness.Logger.Lines);
        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A refund that goes through logs nothing sensitive.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_Success_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created, MollieSamples.Refund("queued", "h1"));

        await harness.Gateway.RefundAsync(
            new RefundInstruction(MollieSamples.PaymentId, 400, "h1", AlreadyRefundedMinor: 0), CancellationToken.None);

        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A refund Mollie refuses, one that ends in a failed status and a broken connection each log nothing
    /// sensitive.</summary>
    /// <param name="scenario">Which failure to set up: <c>refused</c>, <c>failed</c> or <c>transport</c>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("transport")]
    public async Task RefundAsync_Failure_LogsNothingSensitive(string scenario)
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);
        switch (scenario)
        {
            case "refused":
                harness.Handler.Reply(
                    HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.UnprocessableEntity,
                    MollieSamples.Error(422, "Unprocessable Entity"));
                break;
            case "failed":
                harness.Handler.Reply(
                    HttpMethod.Post, MollieSamples.RefundsPath, HttpStatusCode.Created,
                    MollieSamples.Refund("failed", "h1"));
                break;
            default:
                harness.Handler.Fail(
                    HttpMethod.Post, MollieSamples.RefundsPath,
                    new HttpRequestException("connect to api.mollie.com refused"));
                break;
        }

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 400, "h1", AlreadyRefundedMinor: 0),
                CancellationToken.None));

        Assert.NotEmpty(harness.Logger.Lines);
        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>A refund the plugin refuses itself (more than is left) logs nothing sensitive.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_OverTheRemainingAmount_LogsNothingSensitive()
    {
        var harness = new GatewayHarness();
        GivenAPaidPayment(harness);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                new RefundInstruction(MollieSamples.PaymentId, 999999, "h1", AlreadyRefundedMinor: 0),
                CancellationToken.None));

        AssertNothingSensitiveLogged(harness);
    }

    /// <summary>The webhook only asks the host to read the payment again; the read that follows, through the gateway,
    /// logs nothing sensitive either. The endpoint itself holds no logger and no key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Webhook_AndTheReadItTriggers_LogNothingSensitive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));
        var host = new RecordingPaymentHostApi();
        var call = new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/webhook",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = new FakePluginStore(),
            Body = Encoding.UTF8.GetBytes("id=" + MollieSamples.PaymentId),
            ContentType = "application/x-www-form-urlencoded",
        };

        var reply = await new MollieWebhookEndpoint().HandleAsync(call, CancellationToken.None);
        foreach (var id in host.Requested)
        {
            await harness.Gateway.GetStatusAsync(id, CancellationToken.None);
        }

        Assert.Equal(200, reply.Status);
        Assert.Equal(new[] { MollieSamples.PaymentId }, host.Requested.ToArray());
        AssertNothingSensitiveLogged(harness);
    }
}
