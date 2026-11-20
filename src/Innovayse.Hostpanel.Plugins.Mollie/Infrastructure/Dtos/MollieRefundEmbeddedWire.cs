using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The embedded part of a refund list answer.</summary>
/// <param name="Refunds">The refunds of the page.</param>
internal sealed record MollieRefundEmbeddedWire(
    [property: JsonPropertyName("refunds")] IReadOnlyList<MollieRefundWire>? Refunds);
