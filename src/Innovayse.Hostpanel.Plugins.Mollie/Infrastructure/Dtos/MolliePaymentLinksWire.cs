using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The links of a payment.</summary>
/// <param name="Checkout">The checkout page the payer is sent to; absent once the payment can no longer be
/// paid.</param>
internal sealed record MolliePaymentLinksWire([property: JsonPropertyName("checkout")] MollieLinkWire? Checkout);
