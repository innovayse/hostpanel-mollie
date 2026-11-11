using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>Turns a Mollie payment into the status the host understands.</summary>
internal static class MolliePaymentStatusMapper
{
    /// <summary>
    /// Maps a payment. Only <c>paid</c> is paid; an expired, cancelled or failed payment is declined, and everything
    /// Mollie has not finished (open, pending, authorized) or a status this plugin does not know is pending, so an
    /// unknown status can never credit an invoice.
    /// </summary>
    /// <param name="payment">The payment as Mollie reports it.</param>
    /// <returns>The mapped status, with the payment id as transaction id and the amount when paid.</returns>
    public static GatewayPaymentStatus Map(MolliePayment payment)
    {
        switch (MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown))
        {
            case MolliePaymentStatus.Paid:
                var currency = MollieCurrencies.FromAlpha(payment.CurrencyCode);
                return new GatewayPaymentStatus(
                    GatewayPaymentState.Paid,
                    payment.Id,
                    payment.Status,
                    currency is null ? null : MollieCurrencies.ToMinor(payment.Value, currency),
                    currency?.Numeric);
            case MolliePaymentStatus.Expired:
            case MolliePaymentStatus.Canceled:
            case MolliePaymentStatus.Failed:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, payment.Status);
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, payment.Status);
        }
    }
}
