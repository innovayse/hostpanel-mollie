using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// Saving a method within a payment: the payment is the first of a series of the customer, the payer's e-mail address
/// is the billing e-mail, and the status of a paid payment reports the method that was stored.
/// </summary>
public sealed class MollieSavedMethodPaymentTests
{
    /// <summary>The instruction of a payment of 10.50 euros that does not save the method.</summary>
    private static readonly PaymentInstruction Plain = new(
        "INV-1001", 1050, "https://panel.example.test/back", "Invoice 1001", "en");

    /// <summary>Builds a harness whose create-payment call answers with an open payment.</summary>
    /// <returns>The harness.</returns>
    private static GatewayHarness WhereAPaymentCanBeCreated()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, MollieSamples.PaymentsPath, HttpStatusCode.Created, MollieSamples.Payment("open"));
        return harness;
    }

    /// <summary>A payment that is to save the method is the first of the customer's series.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SavingTheMethod_IsAFirstPaymentOfTheCustomer()
    {
        var harness = WhereAPaymentCanBeCreated();
        var instruction = Plain with { SavePaymentMethod = true, CustomerRef = MollieSamples.CustomerId };

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Contains("\"customerId\":\"" + MollieSamples.CustomerId + "\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"sequenceType\":\"first\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains("\"value\":\"10.50\"", sent.Body, StringComparison.Ordinal);
    }

    /// <summary>A payment that saves nothing carries neither customer nor sequence type.</summary>
    /// <param name="save">Whether the host asks to save.</param>
    /// <param name="customerRef">The customer reference the host passes.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false, MollieSamples.CustomerId)]
    [InlineData(true, null)]
    [InlineData(true, "tr_notACustomer")]
    public async Task CreatePaymentAsync_NotSaving_CarriesNoCustomer(bool save, string? customerRef)
    {
        var harness = WhereAPaymentCanBeCreated();
        var instruction = Plain with { SavePaymentMethod = save, CustomerRef = customerRef };

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var body = Assert.Single(harness.Handler.Requests).Body;
        Assert.DoesNotContain("customerId", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sequenceType", body, StringComparison.Ordinal);
    }

    /// <summary>Saving or not saving is a different request, so it never gets the other payment back.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SavingChangesTheIdempotencyKey()
    {
        var harness = WhereAPaymentCanBeCreated();

        await harness.Gateway.CreatePaymentAsync(Plain, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(
            Plain with { SavePaymentMethod = true, CustomerRef = MollieSamples.CustomerId }, CancellationToken.None);

        var keys = harness.Handler.Requests.Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.NotEqual(keys[0], keys[1]);
    }

    /// <summary>The payer's e-mail address goes in as the billing e-mail, which bank transfer needs.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithAPayerEmail_SendsTheBillingEmail()
    {
        var harness = WhereAPaymentCanBeCreated();

        await harness.Gateway.CreatePaymentAsync(
            Plain with { PayerEmail = " payer@example.test " }, CancellationToken.None);

        var body = Assert.Single(harness.Handler.Requests).Body;
        Assert.Contains("\"billingAddress\":{\"email\":\"payer@example.test\"}", body, StringComparison.Ordinal);
    }

    /// <summary>An address that is missing or not a plain address is left out.</summary>
    /// <param name="email">The address the host passes.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("Payer <payer@example.test>")]
    public async Task CreatePaymentAsync_WithAnUnusableEmail_LeavesTheBillingAddressOut(string? email)
    {
        var harness = WhereAPaymentCanBeCreated();

        await harness.Gateway.CreatePaymentAsync(Plain with { PayerEmail = email }, CancellationToken.None);

        Assert.DoesNotContain("billingAddress", Assert.Single(harness.Handler.Requests).Body, StringComparison.Ordinal);
    }

    /// <summary>A paid first payment reports the method its mandate stored.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_PaidFirstPayment_ReportsTheSavedMethod()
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
            HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate());

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(
            new SavedMethod(MollieSamples.MandateId, "Visa", "1234", 8, 2030, false), status.SavedMethod);
    }

    /// <summary>A payment that is not paid, or not the first of a series, reads no mandate.</summary>
    /// <param name="status">The status of the payment.</param>
    /// <param name="sequenceType">The sequence type of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("open", "first")]
    [InlineData("paid", "oneoff")]
    [InlineData("paid", "recurring")]
    public async Task GetStatusAsync_NothingToSave_ReadsNoMandate(string status, string sequenceType)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment(
                status, sequenceType: sequenceType, customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId));

        var reading = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Null(reading.SavedMethod);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>A mandate that cannot be charged, or is unknown, leaves the payment paid with no method.</summary>
    /// <param name="mandate">The mandate answer, or <see langword="null"/> for a mandate Mollie does not know.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("invalid")]
    [InlineData(null)]
    public async Task GetStatusAsync_MandateThatCannotBeCharged_KeepsThePaymentPaidWithNoMethod(string? mandate)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment(
                "paid", sequenceType: "first", customerId: MollieSamples.CustomerId,
                mandateId: MollieSamples.MandateId));
        if (mandate is null)
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.NotFound, MollieSamples.Error(
                    404, "Not Found"));
        }
        else
        {
            harness.Handler.Reply(
                HttpMethod.Get, MollieSamples.MandatePath, HttpStatusCode.OK, MollieSamples.CardMandate(mandate));
        }

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Null(status.SavedMethod);
    }

    /// <summary>
    /// A failure while reading the mandate is raised, so the host asks again and the method is not lost for good.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_OutageReadingTheMandate_IsRaised()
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
            HttpMethod.Get,
            MollieSamples.MandatePath,
            HttpStatusCode.ServiceUnavailable,
            MollieSamples.Error(503, "Service Unavailable"));

        await Assert.ThrowsAsync<MollieApiException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));
    }

    /// <summary>A customer or mandate that is not a Mollie id in a payment answer reads no mandate.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IdsThatAreNotMollieIds_ReadNoMandate()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.PaymentPath,
            HttpStatusCode.OK,
            MollieSamples.Payment("paid", sequenceType: "first", customerId: "../customers", mandateId: "../x"));

        var status = await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Null(status.SavedMethod);
        Assert.Single(harness.Handler.Requests);
    }
}
