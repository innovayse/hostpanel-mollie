using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v2/payments/{id}/refunds</c>.</summary>
/// <param name="Embedded">The refunds of the page.</param>
internal sealed record MollieRefundListWire([property: JsonPropertyName("_embedded")] MollieRefundEmbeddedWire? Embedded)
{
    /// <summary>Converts the wire list into the plugin's own refunds.</summary>
    /// <returns>The refunds, empty when the answer holds none.</returns>
    public IReadOnlyList<MollieRefund> ToDomain()
    {
        return Embedded?.Refunds?.Select(r => r.ToDomain()).ToList() ?? [];
    }
}
