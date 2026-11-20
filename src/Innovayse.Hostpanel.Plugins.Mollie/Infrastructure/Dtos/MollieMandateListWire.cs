using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v2/customers/{id}/mandates</c>.</summary>
/// <param name="Embedded">The mandates of the page.</param>
internal sealed record MollieMandateListWire(
    [property: JsonPropertyName("_embedded")] MollieMandateEmbeddedWire? Embedded)
{
    /// <summary>Converts the wire mandates into the plugin's own mandates.</summary>
    /// <returns>The mandates of the page; empty when the answer holds none.</returns>
    public IReadOnlyList<MollieMandate> ToDomain()
    {
        return Embedded?.Mandates?.Select(m => m.ToDomain()).ToList() ?? [];
    }
}
