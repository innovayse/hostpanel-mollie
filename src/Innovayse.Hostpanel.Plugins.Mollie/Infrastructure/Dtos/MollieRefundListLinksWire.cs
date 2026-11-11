using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The links of a refund list.</summary>
/// <param name="Next">The next page; absent on the last page.</param>
internal sealed record MollieRefundListLinksWire([property: JsonPropertyName("next")] MollieLinkWire? Next);
