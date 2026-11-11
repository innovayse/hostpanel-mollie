namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>Synthetic Mollie answers shaped like the Payments API writes them. Nothing in them is a real id, key or payer.</summary>
internal static class MollieSamples
{
    /// <summary>The payment id every sample uses.</summary>
    public const string PaymentId = "tr_7UhSN1zuXS";

    /// <summary>The path of the sample payment.</summary>
    public const string PaymentPath = "/v2/payments/" + PaymentId;

    /// <summary>The path of the refunds of the sample payment.</summary>
    public const string RefundsPath = PaymentPath + "/refunds";

    /// <summary>The path that creates a payment.</summary>
    public const string PaymentsPath = "/v2/payments";

    /// <summary>The checkout page the sample payment sends the payer to.</summary>
    public const string CheckoutUrl = "https://www.mollie.com/checkout/select-method/7UhSN1zuXS";

    /// <summary>The free text Mollie puts in the <c>detail</c> of an error; no failure of the plugin may repeat it.</summary>
    public const string Detail = "SECRET-DETAIL-TEXT";

    /// <summary>The refund id every sample refund uses.</summary>
    public const string RefundId = "re_4qqhO89gsT";

    /// <summary>Builds a payment answer.</summary>
    /// <param name="status">The payment status word.</param>
    /// <param name="value">The amount as decimal text, or <see langword="null"/> to leave the amount out.</param>
    /// <param name="currency">The alphabetic currency code.</param>
    /// <param name="cancelable">Whether Mollie says the payment can be cancelled.</param>
    /// <param name="checkoutUrl">The checkout address, or <see langword="null"/> to leave the link out.</param>
    /// <param name="id">The payment id the answer carries.</param>
    /// <returns>The JSON.</returns>
    public static string Payment(
        string status,
        string? value = "10.50",
        string currency = "EUR",
        bool cancelable = false,
        string? checkoutUrl = CheckoutUrl,
        string id = PaymentId)
    {
        var links = checkoutUrl is null ? "{}" : "{\"checkout\":{\"href\":\"" + checkoutUrl + "\",\"type\":\"text/html\"}}";
        var amount = value is null ? string.Empty : ",\"amount\":{\"currency\":\"" + currency + "\",\"value\":\"" + value + "\"}";
        var flag = cancelable ? "true" : "false";
        return "{\"resource\":\"payment\",\"id\":\"" + id + "\",\"status\":\"" + status + "\",\"isCancelable\":" + flag
            + amount + ",\"_links\":" + links + "}";
    }

    /// <summary>Builds a refund answer.</summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="hostRefundId">The host refund id kept in the metadata, or <see langword="null"/> for no metadata.</param>
    /// <param name="id">The refund id.</param>
    /// <returns>The JSON.</returns>
    public static string Refund(string status = "queued", string? hostRefundId = null, string id = RefundId)
    {
        var metadata = hostRefundId is null ? "null" : "{\"refundId\":\"" + hostRefundId + "\"}";
        return "{\"resource\":\"refund\",\"id\":\"" + id + "\",\"status\":\"" + status + "\",\"metadata\":" + metadata + "}";
    }

    /// <summary>Builds the answer of the refund list.</summary>
    /// <param name="refunds">The refund objects to embed, already written as JSON.</param>
    /// <returns>The JSON, with no next page.</returns>
    public static string RefundList(params string[] refunds)
    {
        return "{\"count\":" + refunds.Length + ",\"_embedded\":{\"refunds\":[" + string.Join(",", refunds) + "]},\"_links\":{\"next\":null}}";
    }

    /// <summary>Builds the answer of a refund list that has a next page.</summary>
    /// <param name="refunds">The refund objects to embed, already written as JSON.</param>
    /// <returns>The JSON, with a next page link.</returns>
    public static string RefundListWithNextPage(params string[] refunds)
    {
        return "{\"count\":" + refunds.Length + ",\"_embedded\":{\"refunds\":[" + string.Join(",", refunds)
            + "]},\"_links\":{\"next\":{\"href\":\"https://api.mollie.com/v2/payments/" + PaymentId + "/refunds?from=re_next\"}}}";
    }

    /// <summary>Builds an error answer the way Mollie writes it, with a detail the plugin must never repeat.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="title">The title.</param>
    /// <returns>The JSON.</returns>
    public static string Error(int status, string title)
    {
        return "{\"status\":" + status + ",\"title\":\"" + title + "\",\"detail\":\"" + Detail + "\",\"_links\":{}}";
    }
}
