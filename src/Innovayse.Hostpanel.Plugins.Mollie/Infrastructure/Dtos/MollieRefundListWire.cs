using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v2/payments/{id}/refunds</c>.</summary>
/// <param name="Embedded">The refunds of the page.</param>
/// <param name="Links">The links of the page; <c>next</c> is there when more refunds exist.</param>
internal sealed record MollieRefundListWire(
    [property: JsonPropertyName("_embedded")] MollieRefundEmbeddedWire? Embedded,
    [property: JsonPropertyName("_links")] MollieRefundListLinksWire? Links = null)
{
    /// <summary>Converts the wire list into the plugin's own page.</summary>
    /// <returns>The page; its refunds are empty when the answer holds none.</returns>
    public MollieRefundPage ToDomain()
    {
        var refunds = Embedded?.Refunds?.Select(r => r.ToDomain()).ToList() ?? [];
        return new MollieRefundPage(refunds, Links?.Next?.Href is not null);
    }
}
