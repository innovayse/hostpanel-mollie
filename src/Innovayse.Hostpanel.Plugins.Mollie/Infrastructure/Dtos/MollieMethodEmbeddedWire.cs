using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The embedded part of a method list answer.</summary>
/// <param name="Methods">The enabled methods.</param>
internal sealed record MollieMethodEmbeddedWire(
    [property: JsonPropertyName("methods")] IReadOnlyList<MollieMethodWire>? Methods);
