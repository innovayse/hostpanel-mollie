using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// Charging a stored method, a mandate, and finding a charge again by the host's idempotency key. A charge is paid only
/// when Mollie says so, a refusal is a declined result and never an exception, and a retry cannot charge twice.
/// </summary>
public sealed class MollieStoredChargesTests
{
    /// <summary>The idempotency key of the host's attempt every test charges under.</summary>
    private const string AttemptKey = "attempt-0001";

    /// <summary>The numeric code of the euro, the currency of the harness.</summary>
    private const string EuroNumeric = "978";

    /// <summary>The instruction of a charge of 10.50 euros against the sample mandate.</summary>
    private static readonly StoredChargeInstruction Instruction = new(
        MollieSamples.CustomerId,
        MollieSamples.MandateId,
        1050,
        EuroNumeric,
        "INV-1001",
        AttemptKey,
        "https://panel.example.test/back");

    /// <summary>Builds a harness whose mandate is valid and whose recurring payment answers with a status.</summary>
    /// <param name="status">The status of the payment Mollie creates.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness WithAValidMandate(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.Created,
            MollieSamples.Payment(status, sequenceType: "recurring", chargeKey: AttemptKey));
        return harness;
    }

    /// <summary>A paid charge succeeds with the payment as transaction, its amount and its currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_PaidPayment_Succeeds()
    {
        var harness = WithAValidMandate("paid");

        var result = await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
        Assert.Equal(MollieSamples.PaymentId, result.TransactionId);
        Assert.Equal(1050, result.AmountMinor);
        Assert.Equal(EuroNumeric, result.Currency);
        Assert.Null(result.ActionUrl);
    }

    /// <summary>The charge is a recurring payment of the customer against the mandate, keyed by the host's
    /// attempt.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_SendsARecurringPaymentKeyedByTheAttempt()
    {
        var harness = WithAValidMandate("paid");

        await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal(MollieRequestIds.ForCharge(AttemptKey), sent.Headers["Idempotency-Key"]);
        Assert.Contains("\"sequenceType\":\"recurring\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"customerId\":\"" + MollieSamples.CustomerId + "\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"mandateId\":\"" + MollieSamples.MandateId + "\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"10.50\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"description\":\"INV-1001\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"chargeKey\":\"" + AttemptKey + "\"", sent.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("redirectUrl", sent.Body, StringComparison.Ordinal);
    }

    /// <summary>A charge Mollie has accepted but not settled is pending, and reports no transaction.</summary>
    /// <param name="status">The status of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("open")]
    [InlineData("pending")]
    [InlineData("authorized")]
    public async Task ChargeAsync_UnsettledPayment_IsPending(string status)
    {
        var harness = WithAValidMandate(status);

        var result = await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Pending, result.Outcome);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
    }

    /// <summary>A charge that failed, expired or was cancelled is declined.</summary>
    /// <param name="status">The status of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("failed")]
    [InlineData("expired")]
    [InlineData("canceled")]
    public async Task ChargeAsync_FailedPayment_IsDeclined(string status)
    {
        var harness = WithAValidMandate(status);

        var result = await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.Null(result.TransactionId);
    }

    /// <summary>A payment Mollie will not create is declined, never an exception.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_PaymentMollieWillNotCreate_IsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.UnprocessableEntity,
            MollieSamples.Error(422, "Unprocessable Entity"));

        var result = await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
    }

    /// <summary>A mandate that cannot be charged, or that Mollie does not know, is declined and nothing is
    /// created.</summary>
    /// <param name="mandateStatus">The status of the mandate, or <see langword="null"/> for one Mollie does not
    /// know.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("invalid")]
    [InlineData("pending")]
    [InlineData(null)]
    public async Task ChargeAsync_MandateThatCannotBeCharged_IsDeclinedWithoutAPayment(string? mandateStatus)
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

        var result = await harness.Gateway.ChargeAsync(Instruction, CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.PaymentsPath));
    }

    /// <summary>An answer for another mandate is never charged.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_AnswerForAnotherMandate_IsRefused()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate(
                id: "mdt_other0001"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.ChargeAsync(Instruction, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MollieSamples.PaymentsPath));
    }

    /// <summary>A failure other than a refusal of the payment is raised, because the outcome is unknown.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_OutageWhileCreatingThePayment_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.ServiceUnavailable,
            MollieSamples.Error(503, "Service Unavailable"));

        var ex = await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.ChargeAsync(Instruction, CancellationToken.None));

        Assert.Equal(503, ex.HttpStatus);
        Assert.DoesNotContain(MollieSamples.Detail, ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A charge in another currency than the default one is made in that currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_InAnotherMollieCurrency_ChargesInThatCurrency()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());
        harness.Handler.Reply(
            HttpMethod.Post,
            MollieSamples.PaymentsPath,
            HttpStatusCode.Created,
            MollieSamples.Payment("paid", currency: "USD", sequenceType: "recurring", chargeKey: AttemptKey));

        var result = await harness.Gateway.ChargeAsync(Instruction with { Currency = "840" }, CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Contains("\"currency\":\"USD\"", sent.Body, StringComparison.Ordinal);
        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
        Assert.Equal("840", result.Currency);
    }

    /// <summary>A charge taken back by the payer is not a success.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_AChargedBackCharge_IsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList(
                null, MollieSamples.Payment("paid", chargeKey: AttemptKey, chargedBack: "10.50")));

        var lookup = await harness.Gateway.FindChargeAsync(
            MollieSamples.CustomerId, AttemptKey, CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(StoredChargeOutcome.Declined, lookup.Outcome);
    }

    /// <summary>A charge in a currency Mollie does not settle in, or with bad arguments, is refused before any
    /// call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_BadInstruction_IsRefusedBeforeACall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.ChargeAsync(Instruction with { Currency = "051" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.ChargeAsync(Instruction with { IdempotencyKey = " " }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.ChargeAsync(Instruction with { CustomerRef = "tr_x" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.ChargeAsync(Instruction with { MethodRef = "../x" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.ChargeAsync(Instruction with { AmountMinor = 0 }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A blank invoice reference falls back to a fixed statement text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_BlankInvoiceReference_UsesAFixedDescription()
    {
        var harness = WithAValidMandate("paid");

        await harness.Gateway.ChargeAsync(Instruction with { InvoiceReference = " " }, CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Contains("\"description\":\"Hostpanel charge\"", sent.Body, StringComparison.Ordinal);
    }

    /// <summary>A charge found by its key reports how it stands now: paid with the payment, or pending.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_FindsThePaymentOfTheKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList(
                null,
                MollieSamples.Payment("paid", id: "tr_other0001", chargeKey: "another-attempt"),
                MollieSamples.Payment("paid", chargeKey: AttemptKey)));

        var lookup = await harness.Gateway.FindChargeAsync(
            MollieSamples.CustomerId, AttemptKey, CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(StoredChargeOutcome.Succeeded, lookup.Outcome);
        Assert.Equal(MollieSamples.PaymentId, lookup.TransactionId);
        Assert.Equal(1050, lookup.AmountMinor);
        Assert.Equal(EuroNumeric, lookup.Currency);
    }

    /// <summary>A payment that is still pending is found as pending.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_PendingPayment_IsFoundAsPending()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList(null, MollieSamples.Payment("pending", chargeKey: AttemptKey)));

        var lookup = await harness.Gateway.FindChargeAsync(
            MollieSamples.CustomerId, AttemptKey, CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(StoredChargeOutcome.Pending, lookup.Outcome);
        Assert.Null(lookup.TransactionId);
    }

    /// <summary>A key that no payment carries is not found, and the lookup read the whole list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_NoPaymentWithTheKey_IsNotFound()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList(null, MollieSamples.Payment("paid", chargeKey: "another-attempt")));

        var lookup = await harness.Gateway.FindChargeAsync(
            MollieSamples.CustomerId, AttemptKey, CancellationToken.None);

        Assert.False(lookup.Found);
        Assert.Null(lookup.Outcome);
    }

    /// <summary>A charge that is not on the first page is found by following the cursor of the next one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_FollowsTheCursorToTheNextPage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList("tr_cursor0001", MollieSamples.Payment("paid", id: "tr_other0001")));
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList(null, MollieSamples.Payment("paid", chargeKey: AttemptKey)));

        var lookup = await harness.Gateway.FindChargeAsync(
            MollieSamples.CustomerId, AttemptKey, CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(2, harness.Handler.Requests.Count);
        Assert.Contains("from=tr_cursor0001", harness.Handler.Requests[1].Query, StringComparison.Ordinal);
        Assert.DoesNotContain("from=", harness.Handler.Requests[0].Query, StringComparison.Ordinal);
    }

    /// <summary>A customer with more payments than a search reads is raised, never answered as not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_MoreThanASearchReads_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.OK,
            MollieSamples.PaymentList("tr_cursor0001", MollieSamples.Payment("paid", id: "tr_other0001")));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.FindChargeAsync(MollieSamples.CustomerId, AttemptKey, CancellationToken.None));
    }

    /// <summary>A lookup that cannot be answered is raised, and bad arguments are refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_FailureIsRaisedAndBadArgumentsAreRefused()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.CustomerPaymentsPath,
            HttpStatusCode.InternalServerError,
            MollieSamples.Error(500, "Internal Server Error"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.FindChargeAsync(MollieSamples.CustomerId, AttemptKey, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.FindChargeAsync("tr_x", AttemptKey, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.FindChargeAsync(MollieSamples.CustomerId, " ", CancellationToken.None));
        Assert.Single(harness.Handler.Requests);
    }
}
