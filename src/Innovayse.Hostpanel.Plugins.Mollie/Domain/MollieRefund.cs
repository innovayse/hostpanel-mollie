namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>A refund as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="Status">The refund status word exactly as Mollie wrote it, for example <c>queued</c>.</param>
/// <param name="HostRefundId">The host's refund id the plugin stored in the refund's metadata, or
/// <see langword="null"/> when there is none.</param>
internal sealed record MollieRefund(string? Id, string? Status, string? HostRefundId);
