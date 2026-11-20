using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The details of a mandate: what the method behind it looks like.</summary>
/// <param name="CardLabel">The card brand, for a card mandate.</param>
/// <param name="CardNumber">The last four digits of the card, for a card mandate.</param>
/// <param name="CardExpiryDate">The expiry date of the card as <c>yyyy-MM-dd</c>, for a card mandate.</param>
/// <param name="ConsumerAccount">The IBAN of a bank account or the account of a PayPal mandate.</param>
internal sealed record MollieMandateDetailsWire(
    [property: JsonPropertyName("cardLabel")] string? CardLabel,
    [property: JsonPropertyName("cardNumber")] string? CardNumber,
    [property: JsonPropertyName("cardExpiryDate")] string? CardExpiryDate,
    [property: JsonPropertyName("consumerAccount")] string? ConsumerAccount);
