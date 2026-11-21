using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Infrastructure;

/// <summary>The JSON bodies the plugin sends: what each carries, what each leaves out, and the amounts as
/// text.</summary>
public sealed class MollieRequestsTests
{
    /// <summary>The euro, the currency of the sample payments.</summary>
    private static readonly MollieCurrency Euro = MollieCurrencies.FromAlpha("EUR")!;

    /// <summary>The instruction every payment body is built from.</summary>
    private static readonly PaymentInstruction Instruction = new(
        "INV-1001", 1050, "https://panel.example.test/back", "Invoice 1001", "nl");

    /// <summary>Parses a body.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The parsed document; the caller disposes it.</returns>
    private static JsonDocument Parse(string body)
    {
        return JsonDocument.Parse(body);
    }

    /// <summary>The payment carries the amount as text, the description, the return address and the order
    /// number.</summary>
    [Fact]
    public void CreatePayment_CarriesTheAmountTheDescriptionAndTheReturnAddress()
    {
        using var body = Parse(MollieRequests.CreatePayment(Instruction, Euro, null));

        var root = body.RootElement;
        Assert.Equal("EUR", root.GetProperty("amount").GetProperty("currency").GetString());
        Assert.Equal("10.50", root.GetProperty("amount").GetProperty("value").GetString());
        Assert.Equal("Invoice 1001", root.GetProperty("description").GetString());
        Assert.Equal("https://panel.example.test/back", root.GetProperty("redirectUrl").GetString());
        Assert.Equal("INV-1001", root.GetProperty("metadata").GetProperty("orderNumber").GetString());
        Assert.Equal("nl_NL", root.GetProperty("locale").GetString());
        Assert.False(root.TryGetProperty("customerId", out _));
        Assert.False(root.TryGetProperty("sequenceType", out _));
        Assert.False(root.TryGetProperty("billingAddress", out _));
    }

    /// <summary>A blank description is replaced by the order number, and an unknown language leaves the locale
    /// out.</summary>
    [Fact]
    public void CreatePayment_WithoutADescriptionOrAKnownLanguage_UsesTheOrderNumberAndNoLocale()
    {
        var instruction = Instruction with { Description = " ", Language = "hy" };

        using var body = Parse(MollieRequests.CreatePayment(instruction, Euro, null));

        Assert.Equal("INV-1001", body.RootElement.GetProperty("description").GetString());
        Assert.False(body.RootElement.TryGetProperty("locale", out _));
    }

    /// <summary>A payment that saves the method names the customer and is the first of the series.</summary>
    [Fact]
    public void CreatePayment_WithACustomer_IsAFirstPayment()
    {
        using var body = Parse(MollieRequests.CreatePayment(Instruction, Euro, "cst_8wmqcHMN4U"));

        Assert.Equal("cst_8wmqcHMN4U", body.RootElement.GetProperty("customerId").GetString());
        Assert.Equal("first", body.RootElement.GetProperty("sequenceType").GetString());
    }

    /// <summary>The payment names the webhook under the callback address the host gave, with one slash.</summary>
    [Fact]
    public void CreatePayment_WithACallbackAddress_CarriesTheWebhookUrl()
    {
        var instruction = Instruction with { CallbackBaseUrl = "https://panel.example.test/callback/" };

        using var body = Parse(MollieRequests.CreatePayment(instruction, Euro, null));

        Assert.Equal(
            "https://panel.example.test/callback/webhook", body.RootElement.GetProperty("webhookUrl").GetString());
    }

    /// <summary>No callback address, or one that is not an absolute https address, leaves the webhook out.</summary>
    /// <param name="callbackBaseUrl">The address the host gave, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://panel.example.test/callback")]
    [InlineData("/callback")]
    public void CreatePayment_WithoutAUsableCallbackAddress_LeavesTheWebhookOut(string? callbackBaseUrl)
    {
        var instruction = Instruction with { CallbackBaseUrl = callbackBaseUrl };

        using var body = Parse(MollieRequests.CreatePayment(instruction, Euro, null));

        Assert.False(body.RootElement.TryGetProperty("webhookUrl", out _));
    }

    /// <summary>The payer's e-mail address is the billing e-mail when it is a plain address.</summary>
    [Fact]
    public void CreatePayment_WithAnEmail_CarriesTheBillingEmail()
    {
        var instruction = Instruction with { PayerEmail = " payer@example.test " };

        using var body = Parse(MollieRequests.CreatePayment(instruction, Euro, null));

        Assert.Equal(
            "payer@example.test", body.RootElement.GetProperty("billingAddress").GetProperty("email").GetString());
    }

    /// <summary>An address that is blank, not an address or too long is left out.</summary>
    /// <param name="email">The address the host passes.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("not an address")]
    [InlineData("Payer <payer@example.test>")]
    public void CreatePayment_WithAnUnusableEmail_LeavesTheBillingAddressOut(string email)
    {
        using var body = Parse(MollieRequests.CreatePayment(Instruction with { PayerEmail = email }, Euro, null));

        Assert.False(body.RootElement.TryGetProperty("billingAddress", out _));
    }

    /// <summary>An address longer than 255 characters is left out.</summary>
    [Fact]
    public void CreatePayment_WithATooLongEmail_LeavesTheBillingAddressOut()
    {
        var instruction = Instruction with { PayerEmail = new string('a', 250) + "@example.test" };

        using var body = Parse(MollieRequests.CreatePayment(instruction, Euro, null));

        Assert.False(body.RootElement.TryGetProperty("billingAddress", out _));
    }

    /// <summary>The session that only stores a method has a zero amount, no order and a first sequence.</summary>
    [Fact]
    public void SaveMethod_HasNoAmountToPay()
    {
        using var body = Parse(
            MollieRequests.SaveMethod(Euro, "cst_8wmqcHMN4U", "https://panel.example.test/methods"));

        var root = body.RootElement;
        Assert.Equal("0.00", root.GetProperty("amount").GetProperty("value").GetString());
        Assert.Equal("first", root.GetProperty("sequenceType").GetString());
        Assert.Equal("cst_8wmqcHMN4U", root.GetProperty("customerId").GetString());
        Assert.Equal("https://panel.example.test/methods", root.GetProperty("redirectUrl").GetString());
        Assert.False(root.TryGetProperty("metadata", out _));
    }

    /// <summary>The recurring payment names the mandate and keeps the host's key in the metadata.</summary>
    [Fact]
    public void RecurringPayment_NamesTheMandateAndKeepsTheKey()
    {
        using var body = Parse(
            MollieRequests.RecurringPayment(Euro, 1050, "INV-1001", "cst_8wmqcHMN4U", "mdt_h3gAaD5zP", "attempt-1"));

        var root = body.RootElement;
        Assert.Equal("10.50", root.GetProperty("amount").GetProperty("value").GetString());
        Assert.Equal("INV-1001", root.GetProperty("description").GetString());
        Assert.Equal("recurring", root.GetProperty("sequenceType").GetString());
        Assert.Equal("cst_8wmqcHMN4U", root.GetProperty("customerId").GetString());
        Assert.Equal("mdt_h3gAaD5zP", root.GetProperty("mandateId").GetString());
        Assert.Equal("attempt-1", root.GetProperty("metadata").GetProperty("chargeKey").GetString());
        Assert.False(root.TryGetProperty("redirectUrl", out _));
    }

    /// <summary>The customer carries the client reference in its metadata and the contact details that are
    /// usable.</summary>
    [Fact]
    public void Customer_CarriesTheReferenceAndTheUsableContactDetails()
    {
        using var body = Parse(MollieRequests.Customer("client-17", " payer@example.test ", " T. Payer "));

        var root = body.RootElement;
        Assert.Equal("client-17", root.GetProperty("metadata").GetProperty("clientReference").GetString());
        Assert.Equal("payer@example.test", root.GetProperty("email").GetString());
        Assert.Equal("T. Payer", root.GetProperty("name").GetString());
    }

    /// <summary>A missing name and an address that is not usable are left out of the customer.</summary>
    [Fact]
    public void Customer_LeavesOutWhatIsNotUsable()
    {
        using var body = Parse(MollieRequests.Customer("client-17", "not an address", " "));

        Assert.False(body.RootElement.TryGetProperty("email", out _));
        Assert.False(body.RootElement.TryGetProperty("name", out _));
    }

    /// <summary>The refund carries the amount and, when there is one, the host's refund id in the metadata.</summary>
    [Fact]
    public void Refund_CarriesTheAmountAndTheHostRefundId()
    {
        using var withId = Parse(MollieRequests.Refund(Euro, 400, "refund-1"));
        using var without = Parse(MollieRequests.Refund(Euro, 400, null));

        Assert.Equal("4.00", withId.RootElement.GetProperty("amount").GetProperty("value").GetString());
        Assert.Equal("refund-1", withId.RootElement.GetProperty("metadata").GetProperty("refundId").GetString());
        Assert.False(without.RootElement.TryGetProperty("metadata", out _));
    }
}
