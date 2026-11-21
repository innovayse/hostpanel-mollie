using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// The stored methods of a client: the Mollie customer kept per client, the session that stores a method, what it
/// stored, the list with its default, and removal. A method is only ever read through the customer it belongs to.
/// </summary>
public sealed class MollieStoredMethodsTests
{
    /// <summary>The host's reference of the client every test uses.</summary>
    private const string ClientReference = "client-17";

    /// <summary>The key the plugin keeps the customer of the sample client under.</summary>
    private static readonly string CustomerKey = MollieRequestIds.ForCustomer(ClientReference);

    /// <summary>The key the plugin keeps the default method of the sample customer under.</summary>
    private static readonly string DefaultKey = "default:" + MollieSamples.CustomerId;

    /// <summary>Builds a harness whose mandate list answers with the given mandates.</summary>
    /// <param name="mandates">The mandate objects, already written as JSON.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness WithMandates(params string[] mandates)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatesPath, HttpStatusCode.OK, MollieSamples.MandateList(mandates));
        return harness;
    }

    /// <summary>Builds a harness whose first payment of the customer is paid with a mandate.</summary>
    /// <param name="paymentStatus">The status of the payment.</param>
    /// <param name="sequenceType">The sequence type of the payment.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness WithAFirstPayment(string paymentStatus = "paid", string sequenceType = "first")
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment(
                paymentStatus,
                sequenceType: sequenceType,
                customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId));
        return harness;
    }

    /// <summary>A client without a customer gets one, created under a key made from the client reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EnsureCustomerAsync_CreatesAndKeepsTheCustomer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.CustomersPath, HttpStatusCode.Created, MollieSamples.Customer());

        var result = await harness.Gateway.EnsureCustomerAsync(
            new CredentialCustomerContext(ClientReference, "payer@example.test", "T. Payer"), CancellationToken.None);

        Assert.Equal(MollieSamples.CustomerId, result.CustomerRef);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(CustomerKey, sent.Headers["Idempotency-Key"]);
        Assert.Contains("\"name\":\"T. Payer\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"email\":\"payer@example.test\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"clientReference\":\"" + ClientReference + "\"", sent.Body, StringComparison.Ordinal);
        Assert.Equal(MollieSamples.CustomerId, harness.Store.Values[CustomerKey]);
    }

    /// <summary>A client that has a customer gets the same one without a call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EnsureCustomerAsync_ReturnsTheKeptCustomerWithoutACall()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[CustomerKey] = MollieSamples.CustomerId;

        var result = await harness.Gateway.EnsureCustomerAsync(
            new CredentialCustomerContext(ClientReference, null, null), CancellationToken.None);

        Assert.Equal(MollieSamples.CustomerId, result.CustomerRef);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A kept text that is not a customer id is ignored and a customer is created.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EnsureCustomerAsync_IgnoresAKeptTextThatIsNotACustomerId()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[CustomerKey] = "../elsewhere";
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.CustomersPath, HttpStatusCode.Created, MollieSamples.Customer());

        var result = await harness.Gateway.EnsureCustomerAsync(
            new CredentialCustomerContext(ClientReference, null, null), CancellationToken.None);

        Assert.Equal(MollieSamples.CustomerId, result.CustomerRef);
        Assert.Equal(MollieSamples.CustomerId, harness.Store.Values[CustomerKey]);
    }

    /// <summary>An answer without a usable customer id is raised and nothing is kept.</summary>
    /// <param name="answer">The answer Mollie gives.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"tr_notACustomer\"}")]
    public async Task EnsureCustomerAsync_AnswerWithoutACustomerId_IsRaised(string answer)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, MollieSamples.CustomersPath, HttpStatusCode.Created, answer);

        await Assert.ThrowsAsync<MollieApiException>(() => harness.Gateway.EnsureCustomerAsync(
            new CredentialCustomerContext(ClientReference, null, null), CancellationToken.None));

        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A blank client reference is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EnsureCustomerAsync_BlankClientReference_IsRefused()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.EnsureCustomerAsync(
            new CredentialCustomerContext(" ", null, null), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A session is a first payment of the customer with no amount to pay; the payer is sent to Mollie's page and the
    /// payment id is the session id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task BeginSaveMethodAsync_OpensAFirstPaymentWithNoAmount()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));

        var session = await harness.Gateway.BeginSaveMethodAsync(
            new SaveMethodContext(
                MollieSamples.CustomerId, "https://panel.example.test/methods"), CancellationToken.None);

        Assert.Equal(MollieSamples.PaymentId, session.SessionId);
        Assert.Equal(SaveMethodMode.Redirect, session.Mode);
        Assert.Equal(MollieSamples.CheckoutUrl, session.RedirectUrl);
        Assert.Null(session.ClientToken);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Contains("\"value\":\"0.00\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"sequenceType\":\"first\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"customerId\":\"" + MollieSamples.CustomerId + "\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"redirectUrl\":\"https://panel.example.test/methods\"", sent.Body, StringComparison.Ordinal);
    }

    /// <summary>Two sessions are two payments, so each gets its own idempotency key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task BeginSaveMethodAsync_GivesEverySessionItsOwnKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));
        var context = new SaveMethodContext(MollieSamples.CustomerId, "https://panel.example.test/methods");

        await harness.Gateway.BeginSaveMethodAsync(context, CancellationToken.None);
        await harness.Gateway.BeginSaveMethodAsync(context, CancellationToken.None);

        var keys = harness.Handler.Requests.Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.NotEqual(keys[0], keys[1]);
    }

    /// <summary>A page that is not Mollie's, or an answer without an id, is never handed to the host.</summary>
    /// <param name="checkoutUrl">The checkout address Mollie names, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example.test/checkout")]
    [InlineData("http://www.mollie.com/checkout")]
    [InlineData(null)]
    public async Task BeginSaveMethodAsync_PageThatIsNotMollies_IsRaised(string? checkoutUrl)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.Created,
            MollieSamples.Payment("open", checkoutUrl: checkoutUrl));

        await Assert.ThrowsAsync<MollieApiException>(() => harness.Gateway.BeginSaveMethodAsync(
            new SaveMethodContext(
                MollieSamples.CustomerId, "https://panel.example.test/methods"), CancellationToken.None));
    }

    /// <summary>A customer that is not a Mollie id and a return address that is not https are refused before any
    /// call.</summary>
    /// <param name="customer">The customer reference.</param>
    /// <param name="returnUrl">The return address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("tr_notACustomer", "https://panel.example.test/methods")]
    [InlineData(MollieSamples.CustomerId, "http://panel.example.test/methods")]
    [InlineData(MollieSamples.CustomerId, "/relative")]
    public async Task BeginSaveMethodAsync_BadArguments_AreRefusedBeforeACall(string customer, string returnUrl)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            (
                ) => harness.Gateway.BeginSaveMethodAsync(new SaveMethodContext(customer, returnUrl),
                CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A paid first payment with a valid card mandate is the stored method, with its brand, digits and
    /// expiry.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_PaidFirstPayment_ReturnsTheCardMethod()
    {
        var harness = WithAFirstPayment();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());

        var result = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(new SavedMethod(MollieSamples.MandateId, "Visa", "1234", 8, 2030, false), result.Method);
    }

    /// <summary>Completing the same session twice answers the same method and stores nothing twice.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_IsIdempotent()
    {
        var harness = WithAFirstPayment();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());

        var first = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);
        var second = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(first, second);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Method != HttpMethod.Get);
    }

    /// <summary>A session the payer has not finished, or that failed, stored nothing.</summary>
    /// <param name="status">The status of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("open")]
    [InlineData("pending")]
    [InlineData("failed")]
    [InlineData("expired")]
    [InlineData("canceled")]
    public async Task CompleteSaveMethodAsync_UnfinishedSession_SavedNothing(string status)
    {
        var harness = WithAFirstPayment(status);

        var result = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Null(result.Method);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MollieSamples.MandatePath));
    }

    /// <summary>A payment that is not the first of a series stored nothing, however it ended.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_PaymentThatIsNotAFirstPayment_SavedNothing()
    {
        var harness = WithAFirstPayment(sequenceType: "oneoff");

        var result = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.False(result.Saved);
    }

    /// <summary>A mandate that cannot be charged, or that Mollie does not know, stored nothing.</summary>
    /// <param name="mandateStatus">The status of the mandate, or <see langword="null"/> for a mandate Mollie does not
    /// know.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("pending")]
    [InlineData("invalid")]
    [InlineData(null)]
    public async Task CompleteSaveMethodAsync_MandateThatCannotBeCharged_SavedNothing(string? mandateStatus)
    {
        var harness = WithAFirstPayment();
        if (mandateStatus is null)
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.NotFound, MollieSamples.Error(
                    404, "Not Found"));
        }
        else
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate(mandateStatus));
        }

        var result = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.False(result.Saved);
    }

    /// <summary>A session Mollie does not know is nothing saved, not a failure.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_UnknownSession_SavedNothing()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var result = await harness.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.False(result.Saved);
    }

    /// <summary>An answer for another payment, or for another mandate, is never taken for the session.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_AnswersForOtherRecords_AreRefused()
    {
        var other = new GatewayHarness();
        other.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment(
                "paid", id: "tr_Other"));
        var otherMandate = WithAFirstPayment();
        otherMandate.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate(
                id: "mdt_other0001"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => other.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => otherMandate.Gateway.CompleteSaveMethodAsync(MollieSamples.PaymentId, CancellationToken.None));
    }

    /// <summary>
    /// The list holds the mandates that can be charged, newest first, and the newest is the default when none was
    /// chosen.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_ListsUsableMandatesWithTheNewestAsDefault()
    {
        var harness = WithMandates(
            MollieSamples.CardMandate(),
            MollieSamples.BankMandate(),
            MollieSamples.BankMandate("invalid", "mdt_gone00001"));

        var methods = await harness.Gateway.ListMethodsAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Equal(
            new[]
            {
                new SavedMethod(MollieSamples.MandateId, "Visa", "1234", 8, 2030, true),
                new SavedMethod("mdt_bank00001", "SEPA", "0000", 0, 0, false) { Kind = SavedMethodKind.Mandate },
            },
            methods.ToArray());
    }

    /// <summary>
    /// Each method carries its kind: a card, the direct debit mandate and the PayPal wallet, and only the card has an
    /// expiry.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_ReportsTheKindOfEachMethod()
    {
        var harness = WithMandates(
            MollieSamples.CardMandate(), MollieSamples.BankMandate(), MollieSamples.PayPalMandate());

        var methods = await harness.Gateway.ListMethodsAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Equal(
            new[] { SavedMethodKind.Card, SavedMethodKind.Mandate, SavedMethodKind.Wallet },
            methods.Select(m => m.Kind).ToArray());
        Assert.Equal(new[] { true, false, false }, methods.Select(m => m.HasExpiry).ToArray());
    }

    /// <summary>The method the host chose is the default, and a chosen mandate that is gone is not.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_HonoursTheChosenDefaultUnlessItIsGone()
    {
        var harness = WithMandates(MollieSamples.CardMandate(), MollieSamples.BankMandate());
        harness.Store.Values[DefaultKey] = "mdt_bank00001";

        var chosen = await harness.Gateway.ListMethodsAsync(MollieSamples.CustomerId, CancellationToken.None);
        harness.Store.Values[DefaultKey] = "mdt_gone00001";
        var gone = await harness.Gateway.ListMethodsAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Equal("mdt_bank00001", Assert.Single(chosen, m => m.IsDefault).MethodRef);
        Assert.Equal(MollieSamples.MandateId, Assert.Single(gone, m => m.IsDefault).MethodRef);
    }

    /// <summary>A customer with no usable mandate has no methods, and a reference that is not a customer id is
    /// refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_NoUsableMandate_IsEmptyAndBadReferenceIsRefused()
    {
        var harness = WithMandates(MollieSamples.CardMandate("invalid"));

        var methods = await harness.Gateway.ListMethodsAsync(MollieSamples.CustomerId, CancellationToken.None);

        Assert.Empty(methods);
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.ListMethodsAsync("../customers", CancellationToken.None));
    }

    /// <summary>A usable mandate of the customer becomes the default and is kept in the plugin store.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task SetDefaultMethodAsync_KeepsTheChoice()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());

        await harness.Gateway.SetDefaultMethodAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None);

        Assert.Equal(MollieSamples.MandateId, harness.Store.Values[DefaultKey]);
    }

    /// <summary>A mandate that cannot be charged, or is not the customer's, is never made the default.</summary>
    /// <param name="mandateStatus">The status of the mandate, or <see langword="null"/> for one Mollie does not
    /// know.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("invalid")]
    [InlineData(null)]
    public async Task SetDefaultMethodAsync_MandateThatIsNotUsable_IsRefused(string? mandateStatus)
    {
        var harness = new GatewayHarness();
        if (mandateStatus is null)
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.NotFound, MollieSamples.Error(
                    404, "Not Found"));
        }
        else
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate(mandateStatus));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.SetDefaultMethodAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None));

        Assert.Empty(harness.Store.Values);
    }

    /// <summary>Removing a method revokes the mandate and drops the default that pointed at it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_RevokesTheMandateAndDropsItsDefault()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[DefaultKey] = MollieSamples.MandateId;
        harness.Handler.Reply(HttpMethod.Delete, MollieSamples.MandatePath, HttpStatusCode.NoContent, string.Empty);

        await harness.Gateway.RemoveMethodAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Delete, MollieSamples.MandatePath));
        Assert.DoesNotContain(DefaultKey, harness.Store.Values.Keys);
    }

    /// <summary>A mandate that is already gone is removed without a failure, and another default stays.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_MandateAlreadyGone_ChangesNothing()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[DefaultKey] = "mdt_bank00001";
        harness.Handler.Reply(
            HttpMethod.Delete, MollieSamples.MandatePath, HttpStatusCode.NotFound, MollieSamples.Error(
                404, "Not Found"));

        await harness.Gateway.RemoveMethodAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None);

        Assert.Equal("mdt_bank00001", harness.Store.Values[DefaultKey]);
    }

    /// <summary>A refusal other than a missing mandate is raised, and references that are not ids are
    /// refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_OtherRefusal_IsRaisedAndBadReferencesAreRefused()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Delete,
            MollieSamples.MandatePath,
            HttpStatusCode.InternalServerError,
            MollieSamples.Error(500, "Internal Server Error"));

        await Assert.ThrowsAsync<MollieApiException>(() => harness.Gateway.RemoveMethodAsync(
            MollieSamples.CustomerId, MollieSamples.MandateId, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RemoveMethodAsync("tr_bad", MollieSamples.MandateId, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RemoveMethodAsync(MollieSamples.CustomerId, "../x", CancellationToken.None));
    }
}
