using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>One link of a Mollie resource.</summary>
/// <param name="Href">The address the link points to.</param>
internal sealed record MollieLinkWire([property: JsonPropertyName("href")] string? Href);
