namespace Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

/// <summary>
/// The status of a Mollie payment as the Payments API reports it (<c>open</c>, <c>paid</c> and so on). Read with
/// <see cref="MollieWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum MolliePaymentStatus
{
    /// <summary>A status this plugin does not know; treated as not finished.</summary>
    Unknown = 1,

    /// <summary>The payment was created and the payer has not finished paying.</summary>
    Open = 2,

    /// <summary>The payment is started and waits for the payment method to confirm it.</summary>
    Pending = 3,

    /// <summary>The payment is authorized and not yet settled; no money has moved.</summary>
    Authorized = 4,

    /// <summary>The payer did not finish in time and the payment lapsed.</summary>
    Expired = 5,

    /// <summary>The payment was cancelled by the payer or by the merchant.</summary>
    Canceled = 6,

    /// <summary>The payment failed.</summary>
    Failed = 7,

    /// <summary>The payment was paid.</summary>
    Paid = 8,
}
