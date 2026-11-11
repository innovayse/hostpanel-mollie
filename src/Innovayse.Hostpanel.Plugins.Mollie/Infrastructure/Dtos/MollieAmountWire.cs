using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>An amount as Mollie writes it: an alphabetic currency and the value as decimal text.</summary>
/// <param name="Currency">The alphabetic ISO 4217 currency code, for example <c>EUR</c>.</param>
/// <param name="Value">The amount as decimal text with a dot, for example <c>10.50</c>.</param>
internal sealed record MollieAmountWire(
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("value")] string? Value);
