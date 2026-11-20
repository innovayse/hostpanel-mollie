using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A payment method of the profile as the Methods API returns it; only the id is read.</summary>
/// <param name="Id">The method id, for example <c>ideal</c> or <c>creditcard</c>.</param>
internal sealed record MollieMethodWire([property: JsonPropertyName("id")] string? Id);
