namespace Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

/// <summary>
/// The status of a refund as the Payments API reports it. Read with <see cref="MollieWire.Parse{TEnum}"/>.
/// Values start at 1.
/// </summary>
internal enum MollieRefundStatus
{
    /// <summary>A status this plugin does not know; treated as a failed refund.</summary>
    Unknown = 1,

    /// <summary>The refund is queued until the balance can cover it; money will move back.</summary>
    Queued = 2,

    /// <summary>The refund is accepted and will be processed on the next working day; money will move back.</summary>
    Pending = 3,

    /// <summary>The refund is being processed; money will move back.</summary>
    Processing = 4,

    /// <summary>The refund was paid out to the payer.</summary>
    Refunded = 5,

    /// <summary>The refund failed after it was processed.</summary>
    Failed = 6,

    /// <summary>The refund was cancelled before it was processed.</summary>
    Canceled = 7,
}
