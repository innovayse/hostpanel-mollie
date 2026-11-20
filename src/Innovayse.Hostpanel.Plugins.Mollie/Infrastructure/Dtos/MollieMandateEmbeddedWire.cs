using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The embedded part of a mandate list answer.</summary>
/// <param name="Mandates">The mandates of the page.</param>
internal sealed record MollieMandateEmbeddedWire(
    [property: JsonPropertyName("mandates")] IReadOnlyList<MollieMandateWire>? Mandates);
