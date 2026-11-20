using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A refund as the Payments API returns it.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="Status">The refund status word, for example <c>queued</c>.</param>
/// <param name="Metadata">
/// The free-form metadata of the refund. It is any JSON value, so it is kept as it came and only the one member this
/// plugin writes is read from it.
/// </param>
internal sealed record MollieRefundWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("metadata")] JsonElement? Metadata = null)
{
    /// <summary>Converts the wire refund into the plugin's own refund.</summary>
    /// <returns>The refund.</returns>
    public MollieRefund ToDomain()
    {
        return new MollieRefund(Id, Status, ReadHostRefundId());
    }

    /// <summary>Reads the host's refund id from the metadata.</summary>
    /// <returns>The id, or <see langword="null"/> when the metadata is absent, not an object, or holds no text under
    /// the member.</returns>
    private string? ReadHostRefundId()
    {
        if (Metadata is { ValueKind: JsonValueKind.Object } metadata
            && metadata.TryGetProperty(MollieRequests.RefundIdMember, out var member)
            && member.ValueKind == JsonValueKind.String)
        {
            return member.GetString();
        }

        return null;
    }
}
