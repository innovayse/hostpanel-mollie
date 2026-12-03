using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A payment as the Payments API returns it (create, show, cancel and list).</summary>
/// <param name="Id">The Mollie payment id; the gateway order id of this plugin.</param>
/// <param name="Status">The payment status word, for example <c>paid</c>.</param>
/// <param name="Amount">The amount of the payment.</param>
/// <param name="IsCancelable">Whether the payment can still be cancelled; absent is taken as no.</param>
/// <param name="Links">The links of the payment, including the checkout page.</param>
/// <param name="AmountRemaining">The part that can still be refunded; absent when refunds are not available.</param>
/// <param name="SequenceType">The sequence type: <c>oneoff</c>, <c>first</c> or <c>recurring</c>.</param>
/// <param name="CustomerId">The customer the payment belongs to.</param>
/// <param name="MandateId">The mandate the payment created or charged.</param>
/// <param name="AmountChargedBack">The total charged back; absent while it is zero.</param>
/// <param name="Metadata">
/// The free-form metadata of the payment. It is any JSON value, so it is kept as it came and only the one member this
/// plugin writes is read from it.
/// </param>
internal sealed record MolliePaymentWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("amount")] MollieAmountWire? Amount = null,
    [property: JsonPropertyName("isCancelable")] bool? IsCancelable = null,
    [property: JsonPropertyName("_links")] MolliePaymentLinksWire? Links = null,
    [property: JsonPropertyName("amountRemaining")] MollieAmountWire? AmountRemaining = null,
    [property: JsonPropertyName("sequenceType")] string? SequenceType = null,
    [property: JsonPropertyName("customerId")] string? CustomerId = null,
    [property: JsonPropertyName("mandateId")] string? MandateId = null,
    [property: JsonPropertyName("metadata")] JsonElement? Metadata = null,
    [property: JsonPropertyName("amountChargedBack")] MollieAmountWire? AmountChargedBack = null)
{
    /// <summary>Converts the wire payment into the plugin's own payment.</summary>
    /// <returns>The payment.</returns>
    public MolliePayment ToDomain()
    {
        return new MolliePayment(
            Id,
            Status,
            Links?.Checkout?.Href,
            Amount?.Currency,
            Amount?.Value,
            IsCancelable ?? false,
            AmountRemaining?.Value,
            AmountRemaining?.Currency,
            SequenceType,
            CustomerId,
            MandateId,
            ReadChargeKey(),
            AmountChargedBack?.Value,
            AmountChargedBack?.Currency);
    }

    /// <summary>Reads the idempotency key of a stored charge from the metadata.</summary>
    /// <returns>
    /// The key, or <see langword="null"/> when the metadata is absent, not an object, or holds no text under the
    /// member.
    /// </returns>
    private string? ReadChargeKey()
    {
        if (Metadata is { ValueKind: JsonValueKind.Object } metadata
            && metadata.TryGetProperty(MollieRequests.ChargeKeyMember, out var member)
            && member.ValueKind == JsonValueKind.String)
        {
            return member.GetString();
        }

        return null;
    }
}
