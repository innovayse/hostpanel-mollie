using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A customer as the Customers API returns it; only the id is read.</summary>
/// <param name="Id">The customer id, which is the customer reference the host keeps.</param>
internal sealed record MollieCustomerWire([property: JsonPropertyName("id")] string? Id);
