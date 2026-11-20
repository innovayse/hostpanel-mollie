namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>One page of the payments of a customer.</summary>
/// <param name="Payments">The payments of the page, newest first.</param>
/// <param name="After">
/// The cursor of the next page (the id of the payment the next page starts from), or <see langword="null"/> on the last
/// page.
/// </param>
internal sealed record MolliePaymentPage(IReadOnlyList<MolliePayment> Payments, string? After);
