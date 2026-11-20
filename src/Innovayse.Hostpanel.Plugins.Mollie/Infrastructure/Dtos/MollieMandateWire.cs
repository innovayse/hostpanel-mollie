using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A mandate as the Mandates API returns it.</summary>
/// <param name="Id">The mandate id.</param>
/// <param name="Status">The mandate status word, for example <c>valid</c>.</param>
/// <param name="Method">The method word: <c>creditcard</c>, <c>directdebit</c> or <c>paypal</c>.</param>
/// <param name="Details">The details of the method behind the mandate.</param>
internal sealed record MollieMandateWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("method")] string? Method,
    [property: JsonPropertyName("details")] MollieMandateDetailsWire? Details = null)
{
    /// <summary>Converts the wire mandate into the plugin's own mandate.</summary>
    /// <returns>The mandate.</returns>
    public MollieMandate ToDomain()
    {
        return new MollieMandate(
            Id,
            Status,
            Method,
            Details?.CardLabel,
            Details?.CardNumber,
            Details?.CardExpiryDate,
            Details?.ConsumerAccount);
    }
}
