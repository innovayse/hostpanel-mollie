using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The links of a list answer (refunds, mandates or payments).</summary>
/// <param name="Next">The next page; absent on the last page.</param>
internal sealed record MollieListLinksWire([property: JsonPropertyName("next")] MollieLinkWire? Next);
