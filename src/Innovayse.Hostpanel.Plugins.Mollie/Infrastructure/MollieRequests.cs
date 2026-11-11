using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to Mollie.</summary>
internal static class MollieRequests
{
    /// <summary>The metadata member that carries the host's order number on a payment.</summary>
    private const string OrderNumberMember = "orderNumber";

    /// <summary>The metadata member that carries the host's refund id on a refund.</summary>
    public const string RefundIdMember = "refundId";

    /// <summary>
    /// Builds the create-payment body: one payment on Mollie's own checkout page, with the payer returned to the host's URL
    /// whatever the outcome (the host reads the outcome from the status, not from the URL). No method is named, so the
    /// payer chooses on Mollie's page.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="webhookUrl">The address Mollie notifies; <see langword="null"/> to leave it out.</param>
    /// <returns>The JSON body.</returns>
    public static string CreatePayment(PaymentInstruction instruction, MollieCurrency currency, string? webhookUrl)
    {
        var body = new JsonObject
        {
            ["amount"] = Money(currency, instruction.AmountMinor),
            ["description"] = string.IsNullOrWhiteSpace(instruction.Description) ? instruction.OrderNumber : instruction.Description,
            ["redirectUrl"] = instruction.ReturnUrl,
            ["metadata"] = new JsonObject { [OrderNumberMember] = instruction.OrderNumber },
        };
        if (!string.IsNullOrWhiteSpace(webhookUrl))
        {
            body["webhookUrl"] = webhookUrl;
        }

        if (MollieLocales.Resolve(instruction.Language) is { } locale)
        {
            body["locale"] = locale;
        }

        return body.ToJsonString();
    }

    /// <summary>Builds the refund body for a payment.</summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="hostRefundId">The host's refund id to keep in the metadata; <see langword="null"/> to leave the metadata out.</param>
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
        return new JsonObject
        {
            ["currency"] = currency.Alpha,
            ["value"] = MollieCurrencies.ToValueText(amountMinor, currency),
        };
    }
}
