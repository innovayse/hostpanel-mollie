using System.Net.Mail;
using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to Mollie.</summary>
internal static class MollieRequests
{
    /// <summary>The metadata member that carries the host's refund id on a refund.</summary>
    public const string RefundIdMember = "refundId";

    /// <summary>The metadata member that carries the idempotency key of a stored charge on a payment.</summary>
    public const string ChargeKeyMember = "chargeKey";

    /// <summary>The metadata member that carries the host's order number on a payment.</summary>
    private const string OrderNumberMember = "orderNumber";

    /// <summary>The metadata member that carries the host's client reference on a customer.</summary>
    private const string ClientReferenceMember = "clientReference";

    /// <summary>The sequence type of the first payment of a series, which creates the mandate.</summary>
    private const string FirstSequence = "first";

    /// <summary>The sequence type of a payment that charges a mandate without the payer present.</summary>
    private const string RecurringSequence = "recurring";

    /// <summary>The description of the payment that only stores a payment method.</summary>
    private const string SaveMethodDescription = "Save payment method";

    /// <summary>The longest e-mail address put in a request, in characters.</summary>
    private const int MaxEmailLength = 255;

    /// <summary>
    /// Builds the create-payment body: one payment on Mollie's own checkout page, with the payer returned to the host's
    /// URL whatever the outcome (the host reads the outcome from the status, not from the URL). No method is named, so
    /// the payer chooses on Mollie's page. The payer's e-mail address goes in as the billing e-mail, which bank
    /// transfer needs to send its instructions. When the host gives its callback address, the payment is told to notify
    /// the webhook under it. A payment that is to save the method is the first of a series of its
    /// customer, which is what makes Mollie create the mandate.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="customerId">
    /// The Mollie customer the method is saved for, or <see langword="null"/> for a payment that saves nothing.
    /// </param>
    /// <returns>The JSON body.</returns>
    public static string CreatePayment(PaymentInstruction instruction, MollieCurrency currency, string? customerId)
    {
        var body = new JsonObject
        {
            ["amount"] = Money(currency, instruction.AmountMinor),
            ["description"] = string.IsNullOrWhiteSpace(instruction.Description)
                ? instruction.OrderNumber
                : instruction.Description,
            ["redirectUrl"] = instruction.ReturnUrl,
            ["metadata"] = new JsonObject { [OrderNumberMember] = instruction.OrderNumber },
        };
        if (MollieLocales.Resolve(instruction.Language) is { } locale)
        {
            body["locale"] = locale;
        }

        if (UsableEmail(instruction.PayerEmail) is { } email)
        {
            body["billingAddress"] = new JsonObject { ["email"] = email };
        }

        if (MollieWebhook.UrlFor(instruction.CallbackBaseUrl) is { } webhookUrl)
        {
            body["webhookUrl"] = webhookUrl;
        }

        if (customerId is not null)
        {
            body["customerId"] = customerId;
            body["sequenceType"] = FirstSequence;
        }

        return body.ToJsonString();
    }

    /// <summary>
    /// Builds the body of the first payment that only stores a payment method: no amount to pay (zero), and the payer
    /// returned to the host's URL. The payer enters the method on Mollie's page and the mandate is created.
    /// </summary>
    /// <param name="currency">The currency of the zero amount.</param>
    /// <param name="customerId">The Mollie customer the method is saved for.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <returns>The JSON body.</returns>
    public static string SaveMethod(MollieCurrency currency, string customerId, string returnUrl)
    {
        var body = new JsonObject
        {
            ["amount"] = Amount(currency, MollieCurrencies.ToZeroValueText(currency)),
            ["description"] = SaveMethodDescription,
            ["redirectUrl"] = returnUrl,
            ["customerId"] = customerId,
            ["sequenceType"] = FirstSequence,
        };
        return body.ToJsonString();
    }

    /// <summary>
    /// Builds the body of a payment that charges a mandate without the payer present. The idempotency key of the host's
    /// attempt is kept in the metadata, which is how the charge is found again.
    /// </summary>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="amountMinor">The amount to charge, in minor units.</param>
    /// <param name="description">The text on the payer's statement, usually the invoice reference.</param>
    /// <param name="customerId">The Mollie customer.</param>
    /// <param name="mandateId">The mandate to charge.</param>
    /// <param name="chargeKey">The idempotency key of the host's attempt.</param>
    /// <returns>The JSON body.</returns>
    public static string RecurringPayment(
        MollieCurrency currency,
        long amountMinor,
        string description,
        string customerId,
        string mandateId,
        string chargeKey)
    {
        var body = new JsonObject
        {
            ["amount"] = Money(currency, amountMinor),
            ["description"] = description,
            ["customerId"] = customerId,
            ["mandateId"] = mandateId,
            ["sequenceType"] = RecurringSequence,
            ["metadata"] = new JsonObject { [ChargeKeyMember] = chargeKey },
        };
        return body.ToJsonString();
    }

    /// <summary>Builds the body that creates the customer of a client.</summary>
    /// <param name="clientReference">The host's stable reference for the client, kept in the metadata.</param>
    /// <param name="email">The client's e-mail address, or <see langword="null"/>.</param>
    /// <param name="name">The client's name, or <see langword="null"/>.</param>
    /// <returns>The JSON body.</returns>
    public static string Customer(string clientReference, string? email, string? name)
    {
        var body = new JsonObject { ["metadata"] = new JsonObject { [ClientReferenceMember] = clientReference } };
        if (!string.IsNullOrWhiteSpace(name))
        {
            body["name"] = name.Trim();
        }

        if (UsableEmail(email) is { } address)
        {
            body["email"] = address;
        }

        return body.ToJsonString();
    }

    /// <summary>Builds the refund body for a payment.</summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="hostRefundId">
    /// The host's refund id to keep in the metadata; <see langword="null"/> to leave the metadata out.
    /// </param>
    /// <returns>The JSON body.</returns>
    public static string Refund(MollieCurrency currency, long amountMinor, string? hostRefundId)
    {
        var body = new JsonObject { ["amount"] = Money(currency, amountMinor) };
        if (hostRefundId is not null)
        {
            body["metadata"] = new JsonObject { [RefundIdMember] = hostRefundId };
        }

        return body.ToJsonString();
    }

    /// <summary>Builds a Mollie amount object.</summary>
    /// <param name="currency">The currency.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The JSON object.</returns>
    private static JsonObject Money(MollieCurrency currency, long amountMinor)
    {
        return Amount(currency, MollieCurrencies.ToValueText(amountMinor, currency));
    }

    /// <summary>Builds a Mollie amount object from a value already written as Mollie's decimal text.</summary>
    /// <param name="currency">The currency.</param>
    /// <param name="valueText">The decimal text of the amount.</param>
    /// <returns>The JSON object.</returns>
    private static JsonObject Amount(MollieCurrency currency, string valueText)
    {
        return new JsonObject
        {
            ["currency"] = currency.Alpha,
            ["value"] = valueText,
        };
    }

    /// <summary>
    /// Takes an e-mail address for a request when Mollie can be expected to accept it: a plain address, no longer than
    /// the field. Anything else is left out, so a strange address never fails the payment.
    /// </summary>
    /// <param name="email">The address the host knows, or <see langword="null"/>.</param>
    /// <returns>The trimmed address, or <see langword="null"/> when there is none or it is not usable.</returns>
    private static string? UsableEmail(string? email)
    {
        var trimmed = email?.Trim();
        return !string.IsNullOrEmpty(trimmed)
            && trimmed.Length <= MaxEmailLength
            && MailAddress.TryCreate(trimmed, out var parsed)
            && string.Equals(parsed.Address, trimmed, StringComparison.Ordinal)
            ? trimmed
            : null;
    }
}
