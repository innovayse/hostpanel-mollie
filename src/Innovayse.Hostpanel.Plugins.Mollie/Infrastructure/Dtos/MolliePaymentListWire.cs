using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v2/customers/{id}/payments</c>.</summary>
/// <param name="Embedded">The payments of the page.</param>
/// <param name="Links">The links of the page; <c>next</c> is there when more payments exist.</param>
internal sealed record MolliePaymentListWire(
    [property: JsonPropertyName("_embedded")] MolliePaymentEmbeddedWire? Embedded,
    [property: JsonPropertyName("_links")] MollieListLinksWire? Links = null)
{
    /// <summary>The query parameter of the next page address that names the payment the page starts from.</summary>
    private const string CursorParameter = "from";

    /// <summary>Converts the wire list into the plugin's own page.</summary>
    /// <returns>The page; its payments are empty when the answer holds none.</returns>
    public MolliePaymentPage ToDomain()
    {
        var payments = Embedded?.Payments?.Select(p => p.ToDomain()).ToList() ?? [];
        return new MolliePaymentPage(payments, ReadCursor());
    }

    /// <summary>Reads the cursor of the next page from the address Mollie gives for it.</summary>
    /// <returns>
    /// The id the next page starts from, or <see langword="null"/> on the last page or when the address names none.
    /// </returns>
    private string? ReadCursor()
    {
        if (!Uri.TryCreate(Links?.Next?.Href, UriKind.Absolute, out var next))
        {
            return null;
        }

        foreach (var pair in next.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0] == CursorParameter)
            {
                var cursor = Uri.UnescapeDataString(parts[1]);
                return cursor.Length > 0 ? cursor : null;
            }
        }

        return null;
    }
}
