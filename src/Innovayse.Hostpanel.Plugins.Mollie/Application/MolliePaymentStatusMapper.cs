using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>Turns a Mollie payment into the status the host understands.</summary>
internal static class MolliePaymentStatusMapper
{
    /// <summary>
    /// Maps a payment. A payment is paid only when Mollie says <c>paid</c> and the answer checks out: it is the payment
    /// that was asked for, in a currency this plugin knows, with an amount that reads exactly. Otherwise it is pending,
    /// which credits nothing, so a half-readable answer never pays an invoice. An expired, cancelled or failed payment
    /// is declined, and everything Mollie has not finished (open, pending, authorized) or a status this plugin does not
    /// know is pending.
    /// </summary>
    /// <param name="payment">The payment as Mollie reports it.</param>
    /// <param name="requestedId">The payment id the host asked about.</param>
    /// <param name="logger">Logger for the warning written when a paid answer does not check out.</param>
    /// <returns>The mapped status, with the payment id as transaction id and the amount when paid.</returns>
    public static GatewayPaymentStatus Map(MolliePayment payment, string requestedId, ILogger logger)
    {
        var status = MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown);
        switch (status)
        {
            case MolliePaymentStatus.Paid:
                return MapPaid(payment, requestedId, status, logger);
            case MolliePaymentStatus.Expired:
            case MolliePaymentStatus.Canceled:
            case MolliePaymentStatus.Failed:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, payment.Status);
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, payment.Status);
        }
    }

    /// <summary>Maps a payment Mollie calls paid, failing closed when the answer does not check out.</summary>
    /// <param name="payment">The payment as Mollie reports it.</param>
    /// <param name="requestedId">The payment id the host asked about.</param>
    /// <param name="status">The parsed status, for the log.</param>
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>Paid when the id, currency and amount are all good, otherwise pending.</returns>
    private static GatewayPaymentStatus MapPaid(
        MolliePayment payment, string requestedId, MolliePaymentStatus status, ILogger logger)
    {
        var currency = MollieCurrencies.FromAlpha(payment.CurrencyCode);
        var amountMinor = currency is null ? null : MollieCurrencies.ToMinor(payment.Value, currency);
        if (!payment.IsFor(requestedId) || currency is null || amountMinor is null)
        {
            logger.LogWarning(
                "Mollie payment {PaymentId} reads {Status} but its id, currency or amount does not check out, "
                + "so it is reported as pending",
                requestedId,
                status);
            return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, payment.Status);
        }

        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid, payment.Id, payment.Status, amountMinor, currency.Numeric);
    }
}
