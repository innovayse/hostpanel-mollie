using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The embedded part of a payment list answer.</summary>
/// <param name="Payments">The payments of the page.</param>
internal sealed record MolliePaymentEmbeddedWire(
    [property: JsonPropertyName("payments")] IReadOnlyList<MolliePaymentWire>? Payments);
