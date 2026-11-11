namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>One page of the refunds of a payment.</summary>
/// <param name="Refunds">The refunds of the page.</param>
/// <param name="HasMore">Whether Mollie says there are more refunds than the page holds.</param>
internal sealed record MollieRefundPage(IReadOnlyList<MollieRefund> Refunds, bool HasMore);
