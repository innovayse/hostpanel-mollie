using System.Net;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Infrastructure;

/// <summary>
/// The low-level client's calls for customers, mandates, recurring payments, the payments of a customer and the enabled
/// methods: what is asked, how the answers are read and what a failure reveals.
/// </summary>
public sealed class MollieApiClientStoredMethodTests
{
    /// <summary>The euro, the currency of the sample charges.</summary>
    private static readonly MollieCurrency Euro = MollieCurrencies.FromAlpha("EUR")!;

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

    /// <summary>A customer is created under the idempotency key and its id is read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateCustomerAsync_SendsTheKeyAndReadsTheId()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, MollieSamples.CustomersPath, HttpStatusCode.Created, MollieSamples.Customer());

        var id = await CreateClient(handler).CreateCustomerAsync(
            "client-17", "payer@example.test", "T. Payer", "key-1", CancellationToken.None);

        Assert.Equal(MollieSamples.CustomerId, id);
        Assert.Equal("key-1", Assert.Single(handler.Requests).Headers["Idempotency-Key"]);
    }

    /// <summary>An answer without an id gives no id, for the caller to refuse.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateCustomerAsync_AnswerWithoutAnId_GivesNone()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post, MollieSamples.CustomersPath, HttpStatusCode.Created, MollieSamples.Customer(null));

        var id = await CreateClient(
            handler).CreateCustomerAsync("client-17", null, null, "key-1", CancellationToken.None);

        Assert.Null(id);
    }

    /// <summary>The mandates of a customer are read with the card details of each.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMandatesAsync_ReadsTheMandates()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.MandatesPath,
            HttpStatusCode.OK,
            MollieSamples.MandateList(MollieSamples.CardMandate(), MollieSamples.BankMandate()));

        var mandates = await CreateClient(handler).ListMandatesAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Equal(2, mandates.Count);
        Assert.Equal(
            new MollieMandate(MollieSamples.MandateId, "valid", "creditcard", "Visa", "1234", "2030-08-31", null),
            mandates[0]);
        Assert.Equal("?limit=250", Assert.Single(handler.Requests).Query);
    }

    /// <summary>An answer with no mandates is an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMandatesAsync_AnswerWithNoMandates_IsEmpty()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.MandatesPath, HttpStatusCode.OK, "{\"count\":0}");

        var mandates = await CreateClient(handler).ListMandatesAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Empty(mandates);
    }

    /// <summary>One mandate is read from its own path under the customer.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetMandateAsync_ReadsOneMandateUnderTheCustomer()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK,
            MollieSamples.BankMandate(id: MollieSamples.MandateId));

        var mandate = await CreateClient(handler).GetMandateAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None);

        Assert.Equal(MollieSamples.MandateId, mandate.Id);
        Assert.Equal("directdebit", mandate.Method);
        Assert.Equal("NL55INGB0000000000", mandate.ConsumerAccount);
    }

    /// <summary>A mandate is revoked with a DELETE and an answer without a body counts as done.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RevokeMandateAsync_DeletesTheMandate()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Delete, MollieSamples.MandatePath, HttpStatusCode.NoContent, string.Empty);

        await CreateClient(handler).RevokeMandateAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, Assert.Single(handler.Requests).Method);
    }

    /// <summary>A refusal is raised with its status and title only, never the detail Mollie wrote.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RevokeMandateAsync_Refusal_IsRaisedWithoutTheDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Delete, MollieSamples.MandatePath, HttpStatusCode.Forbidden, MollieSamples.Error(
                403, "Forbidden"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(() => CreateClient(handler).RevokeMandateAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None));

        Assert.Equal(403, ex.HttpStatus);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The recurring payment is created under the key and its answer is read with the charge key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRecurringPaymentAsync_SendsTheKeyAndReadsTheChargeKey()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.Created,
            MollieSamples.Payment(
                "paid",
                sequenceType: "recurring",
                customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId,
                chargeKey: "attempt-1"));

        var payment = await CreateClient(handler).CreateRecurringPaymentAsync(
            Euro,
            1050,
            "INV-1001",
            MollieSamples.CustomerId,
            MollieSamples.MandateId,
            "attempt-1",
            "key-1",
            CancellationToken.None);

        Assert.Equal("key-1", Assert.Single(handler.Requests).Headers["Idempotency-Key"]);
        Assert.Equal("recurring", payment.SequenceType);
        Assert.Equal(MollieSamples.CustomerId, payment.CustomerId);
        Assert.Equal(MollieSamples.MandateId, payment.MandateId);
        Assert.Equal("attempt-1", payment.ChargeKey);
    }

    /// <summary>A payment list is read with the cursor of its next page, and the last page has none.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListCustomerPaymentsAsync_ReadsThePaymentsAndTheCursor()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList("tr_cursor0001", MollieSamples.Payment("paid", chargeKey: "attempt-1")));
        handler.Reply(
            HttpMethod.Get, MollieSamples.CustomerPaymentsPath, HttpStatusCode.OK, MollieSamples.PaymentList(null));
        var client = CreateClient(handler);

        var first = await client.ListCustomerPaymentsAsync(MollieSamples.CustomerId, null, CancellationToken.None);
        var last = await client.ListCustomerPaymentsAsync(
            MollieSamples.CustomerId, "tr_cursor0001", CancellationToken.None);

        Assert.Equal("tr_cursor0001", first.After);
        Assert.Equal("attempt-1", Assert.Single(first.Payments).ChargeKey);
        Assert.Null(last.After);
        Assert.Empty(last.Payments);
        Assert.Contains("from=tr_cursor0001", handler.Requests[1].Query, StringComparison.Ordinal);
    }

    /// <summary>A next page address without a cursor, or one that is not an address, gives no cursor.</summary>
    /// <param name="href">The address Mollie gives for the next page.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://api.mollie.com/v2/customers/cst_1/payments?limit=250")]
    [InlineData("https://api.mollie.com/v2/customers/cst_1/payments?from=&limit=250")]
    [InlineData("not an address")]
    public async Task ListCustomerPaymentsAsync_NextPageWithoutACursor_GivesNone(string href)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            "{\"_embedded\":{\"payments\":[]},\"_links\":{\"next\":{\"href\":\"" + href + "\"}}}");

        var page = await CreateClient(handler).ListCustomerPaymentsAsync(
            MollieSamples.CustomerId, null, CancellationToken.None);

        Assert.Null(page.After);
    }

    /// <summary>The enabled methods are read as ids, and an id that is not a plain word is dropped.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_ReadsPlainMethodIds()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MollieSamples.MethodsPath,
            HttpStatusCode.OK,
            MollieSamples.MethodList("ideal", "credit_card", "Bad Id", string.Empty, new string('a', 40)));

        var ids = await CreateClient(handler).ListMethodsAsync(CancellationToken.None);

        Assert.Equal(new[] { "ideal", "credit_card" }, ids.ToArray());
    }

    /// <summary>An answer with no methods gives an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_AnswerWithNoMethods_IsEmpty()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, "{\"count\":0}");

        Assert.Empty(await CreateClient(handler).ListMethodsAsync(CancellationToken.None));
    }

    /// <summary>An answer that is not JSON is raised as a failure without a status.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_AnswerThatIsNotJson_IsRaised()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, "<html>no</html>");

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => CreateClient(handler).ListMethodsAsync(CancellationToken.None));

        Assert.Equal(MollieApiException.TransportFailure, ex.HttpStatus);
    }
}
