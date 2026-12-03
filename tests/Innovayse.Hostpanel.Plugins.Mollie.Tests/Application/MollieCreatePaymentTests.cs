using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>Starting a payment: what is sent to Mollie, what the payer is redirected to, and what is refused.</summary>
public class MollieCreatePaymentTests
{
    /// <summary>A payment instruction the host would send.</summary>
    private static readonly PaymentInstruction Instruction = new(
        "INV-1", 1050, "https://shop.example.test/back", "Invoice 1", "en");

    /// <summary>The payer is redirected to the checkout page Mollie names, and the payment id is the gateway order
    /// id.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ReturnsTheCheckoutSession()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        var session = await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(MollieSamples.PaymentId, session.GatewayOrderId);
        Assert.Equal(MollieSamples.CheckoutUrl, session.RedirectUrl);
    }

    /// <summary>The body carries the configured currency and the amount in the decimal text of that currency, and no
    /// webhook address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheConfiguredCurrency()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = "JPY" });
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        var body = Assert.Single(harness.Handler.Requests).Body;
        Assert.Contains("\"currency\":\"JPY\"", body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"1050\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("webhookUrl", body, StringComparison.Ordinal);
    }

    /// <summary>The currency the host names wins over the default of the setting, so an invoice is charged in its
    /// own currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ChargesInTheCurrencyOfTheInvoice()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        await harness.Gateway.CreatePaymentAsync(Instruction with { Currency = "392" }, CancellationToken.None);

        var body = Assert.Single(harness.Handler.Requests).Body;
        Assert.Contains("\"currency\":\"JPY\"", body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"1050\"", body, StringComparison.Ordinal);
    }

    /// <summary>Two invoices that differ only in currency are two payments, so the idempotency key differs.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AnotherCurrencyIsAnotherIdempotencyKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        await harness.Gateway.CreatePaymentAsync(Instruction with { Currency = "978" }, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction with { Currency = "840" }, CancellationToken.None);

        var keys = harness.Handler.Requests.Select(r => r.Headers["Idempotency-Key"]).Distinct().ToList();
        Assert.Equal(2, keys.Count);
    }

    /// <summary>A currency Mollie does not settle in is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_CurrencyMollieDoesNotSettleIn_IsRefusedBeforeACall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction with { Currency = "051" }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A retry of the same request repeats the idempotency key, and a changed amount does not.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RepeatsTheKeyOnlyForTheSameRequest()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction with { AmountMinor = 2000 }, CancellationToken.None);

        var keys = harness.Handler.Requests.Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>
    /// A host that gives its callback address has the payment told to notify the webhook under it, and the payment key
    /// is the same with or without that address, so a retry across an upgrade never creates a second payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithACallbackAddress_NamesTheWebhook()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));
        var instruction = Instruction with
        {
            CallbackBaseUrl = "https://panel.example.test/api/plugins/mollie/callback",
        };

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(
            instruction with { CallbackBaseUrl = "https://other.example.test/callback" }, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        var requests = harness.Handler.Requests;
        Assert.Contains(
            "\"webhookUrl\":\"https://panel.example.test/api/plugins/mollie/callback/webhook\"",
            requests[0].Body,
            StringComparison.Ordinal);
        Assert.Equal(requests[0].Headers["Idempotency-Key"], requests[1].Headers["Idempotency-Key"]);
        Assert.Equal(requests[0].Headers["Idempotency-Key"], requests[2].Headers["Idempotency-Key"]);
    }

    /// <summary>A return address that is not https is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesAReturnUrlThatIsNotHttps()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(
                Instruction with { ReturnUrl = "http://shop.example.test/back" }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An address that is not Mollie's is never handed to the host as a redirect.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesACheckoutThatIsNotOnMollie()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.Created,
            MollieSamples.Payment("open", checkoutUrl: "https://evil.example.test/pay"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));
    }

    /// <summary>An answer without a checkout link is a failure, not an empty redirect.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesAnAnswerWithoutACheckout()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created,
            MollieSamples.Payment("open", checkoutUrl: null));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));
    }

    /// <summary>A refusal by Mollie is raised and reveals neither the key nor Mollie's free text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RaisesARefusalWithoutLeaking()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.UnprocessableEntity,
            MollieSamples.Error(422, "Unprocessable Entity"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(422, ex.HttpStatus);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
    }
}
