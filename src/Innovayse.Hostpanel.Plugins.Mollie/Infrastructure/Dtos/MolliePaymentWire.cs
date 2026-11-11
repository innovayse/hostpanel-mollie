using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>A payment as the Payments API returns it (create, show and cancel).</summary>
/// <param name="Id">The Mollie payment id; the gateway order id of this plugin.</param>
/// <param name="Status">The payment status word, for example <c>paid</c>.</param>
/// <param name="Amount">The amount of the payment.</param>
/// <param name="IsCancelable">Whether the payment can still be cancelled; absent is taken as no.</param>
/// <param name="Links">The links of the payment, including the checkout page.</param>
internal sealed record MolliePaymentWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("amount")] MollieAmountWire? Amount = null,
    [property: JsonPropertyName("isCancelable")] bool? IsCancelable = null,
    [property: JsonPropertyName("_links")] MolliePaymentLinksWire? Links = null)
{
    /// <summary>Converts the wire payment into the plugin's own payment.</summary>
    /// <returns>The payment.</returns>
    public MolliePayment ToDomain()
    {
        return new MolliePayment(Id, Status, Links?.Checkout?.Href, Amount?.Currency, Amount?.Value, IsCancelable ?? false);
    }
}
