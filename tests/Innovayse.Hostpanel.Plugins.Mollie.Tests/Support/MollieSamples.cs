namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>
/// Synthetic Mollie answers shaped like the Mollie API writes them. Nothing in them is a real id, key or payer.
/// </summary>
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

    /// <summary>The path that creates a customer.</summary>
    public const string CustomersPath = "/v2/customers";

    /// <summary>The path of the methods enabled for the profile.</summary>
    public const string MethodsPath = "/v2/methods";

    /// <summary>The customer id every sample uses.</summary>
    public const string CustomerId = "cst_8wmqcHMN4U";

    /// <summary>The mandate id every sample uses.</summary>
    public const string MandateId = "mdt_h3gAaD5zP";

    /// <summary>The path of the payments of the sample customer.</summary>
    public const string CustomerPaymentsPath = CustomersPath + "/" + CustomerId + "/payments";

    /// <summary>The path of the mandates of the sample customer.</summary>
    public const string MandatesPath = CustomersPath + "/" + CustomerId + "/mandates";

    /// <summary>The path of the sample mandate.</summary>
    public const string MandatePath = MandatesPath + "/" + MandateId;

    /// <summary>The checkout page the sample payment sends the payer to.</summary>
    public const string CheckoutUrl = "https://www.mollie.com/checkout/select-method/7UhSN1zuXS";

    /// <summary>
    /// The free text Mollie puts in the <c>detail</c> of an error; no failure of the plugin may repeat it.
    /// </summary>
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
    /// <param name="remaining">
    /// The remaining refundable amount as decimal text; <c>"same"</c> repeats <paramref name="value"/> and
    /// <see langword="null"/> leaves the member out.
    /// </param>
    /// <param name="sequenceType">The sequence type word, or <see langword="null"/> to leave it out.</param>
    /// <param name="customerId">The customer id, or <see langword="null"/> to leave it out.</param>
    /// <param name="mandateId">The mandate id, or <see langword="null"/> to leave it out.</param>
    /// <param name="chargeKey">The idempotency key kept in the metadata, or <see langword="null"/> for none.</param>
    /// <param name="chargedBack">
    /// The amount charged back as decimal text; <see langword="null"/> leaves the member out, as Mollie does while the
    /// total is zero.
    /// </param>
    /// <param name="chargedBackCurrency">The alphabetic currency code of the amount charged back.</param>
    /// <returns>The JSON.</returns>
    public static string Payment(
        string status,
        string? value = "10.50",
        string currency = "EUR",
        bool cancelable = false,
        string? checkoutUrl = CheckoutUrl,
        string id = PaymentId,
        string? remaining = "same",
        string? sequenceType = null,
        string? customerId = null,
        string? mandateId = null,
        string? chargeKey = null,
        string? chargedBack = null,
        string chargedBackCurrency = "EUR")
    {
        var links = checkoutUrl is null
            ? "{}"
            : "{\"checkout\":{\"href\":\"" + checkoutUrl + "\",\"type\":\"text/html\"}}";
        var amount = Money("amount", value, currency);
        var left = Money("amountRemaining", remaining == "same" ? value : remaining, currency);
        var flag = cancelable ? "true" : "false";
        var members = new List<string>
        {
            "\"resource\":\"payment\"",
            "\"id\":\"" + id + "\"",
            "\"status\":\"" + status + "\"",
            "\"isCancelable\":" + flag,
            "\"_links\":" + links,
        };
        AddIfPresent(members, amount);
        AddIfPresent(members, left);
        AddIfPresent(members, Money("amountChargedBack", chargedBack, chargedBackCurrency));
        AddText(members, "sequenceType", sequenceType);
        AddText(members, "customerId", customerId);
        AddText(members, "mandateId", mandateId);
        if (chargeKey is not null)
        {
            members.Add("\"metadata\":{\"chargeKey\":\"" + chargeKey + "\"}");
        }

        return "{" + string.Join(",", members) + "}";
    }

    /// <summary>Builds a refund answer.</summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="hostRefundId">The host refund id kept in the metadata, or <see langword="null"/> for no
    /// metadata.</param>
    /// <param name="id">The refund id.</param>
    /// <returns>The JSON.</returns>
    public static string Refund(string status = "queued", string? hostRefundId = null, string id = RefundId)
    {
        var metadata = hostRefundId is null ? "null" : "{\"refundId\":\"" + hostRefundId + "\"}";
        return "{\"resource\":\"refund\",\"id\":\"" + id + "\",\"status\":\"" + status + "\",\"metadata\":"
            + metadata + "}";
    }

    /// <summary>Builds the answer of the refund list.</summary>
    /// <param name="refunds">The refund objects to embed, already written as JSON.</param>
    /// <returns>The JSON, with no next page.</returns>
    public static string RefundList(params string[] refunds)
    {
        return "{\"count\":" + refunds.Length + ",\"_embedded\":{\"refunds\":[" + string.Join(",", refunds)
            + "]},\"_links\":{\"next\":null}}";
    }

    /// <summary>Builds the answer of a refund list that has a next page.</summary>
    /// <param name="refunds">The refund objects to embed, already written as JSON.</param>
    /// <returns>The JSON, with a next page link.</returns>
    public static string RefundListWithNextPage(params string[] refunds)
    {
        return "{\"count\":" + refunds.Length + ",\"_embedded\":{\"refunds\":[" + string.Join(",", refunds)
            + "]},\"_links\":{\"next\":{\"href\":\"https://api.mollie.com/v2/payments/" + PaymentId
            + "/refunds?from=re_next\"}}}";
    }

    /// <summary>Builds a customer answer.</summary>
    /// <param name="id">The customer id; <see langword="null"/> leaves it out.</param>
    /// <returns>The JSON.</returns>
    public static string Customer(string? id = CustomerId)
    {
        var member = id is null ? string.Empty : "\"id\":\"" + id + "\",";
        return "{\"resource\":\"customer\"," + member + "\"mode\":\"test\"}";
    }

    /// <summary>Builds a card mandate answer.</summary>
    /// <param name="status">The mandate status word.</param>
    /// <param name="id">The mandate id.</param>
    /// <param name="expiry">The expiry date of the card as <c>yyyy-MM-dd</c>.</param>
    /// <returns>The JSON.</returns>
    public static string CardMandate(string status = "valid", string id = MandateId, string expiry = "2030-08-31")
    {
        return "{\"resource\":\"mandate\",\"id\":\"" + id + "\",\"status\":\"" + status
            + "\",\"method\":\"creditcard\",\"details\":{\"cardHolder\":\"T. Payer\",\"cardNumber\":\"1234\","
            + "\"cardLabel\":\"Visa\",\"cardExpiryDate\":\"" + expiry + "\"}}";
    }

    /// <summary>Builds a bank account mandate answer.</summary>
    /// <param name="status">The mandate status word.</param>
    /// <param name="id">The mandate id.</param>
    /// <returns>The JSON.</returns>
    public static string BankMandate(string status = "valid", string id = "mdt_bank00001")
    {
        return "{\"resource\":\"mandate\",\"id\":\"" + id + "\",\"status\":\"" + status
            + "\",\"method\":\"directdebit\",\"details\":{\"consumerName\":\"T. Payer\","
            + "\"consumerAccount\":\"NL55INGB0000000000\",\"consumerBic\":\"INGBNL2A\"}}";
    }

    /// <summary>Builds a PayPal mandate answer.</summary>
    /// <param name="status">The mandate status word.</param>
    /// <param name="id">The mandate id.</param>
    /// <returns>The JSON.</returns>
    public static string PayPalMandate(string status = "valid", string id = "mdt_paypal0001")
    {
        return "{\"resource\":\"mandate\",\"id\":\"" + id + "\",\"status\":\"" + status
            + "\",\"method\":\"paypal\",\"details\":{\"consumerName\":\"T. Payer\","
            + "\"consumerAccount\":\"payer@example.test\"}}";
    }

    /// <summary>Builds the answer of the mandate list.</summary>
    /// <param name="mandates">The mandate objects to embed, already written as JSON.</param>
    /// <returns>The JSON.</returns>
    public static string MandateList(params string[] mandates)
    {
        return "{\"count\":" + mandates.Length + ",\"_embedded\":{\"mandates\":[" + string.Join(",", mandates)
            + "]},\"_links\":{\"next\":null}}";
    }

    /// <summary>Builds the answer of the payment list of a customer.</summary>
    /// <param name="nextFrom">The cursor of the next page, or <see langword="null"/> for the last page.</param>
    /// <param name="payments">The payment objects to embed, already written as JSON.</param>
    /// <returns>The JSON.</returns>
    public static string PaymentList(string? nextFrom, params string[] payments)
    {
        var next = nextFrom is null
            ? "null"
            : "{\"href\":\"https://api.mollie.com/v2/customers/" + CustomerId + "/payments?from=" + nextFrom
                + "&limit=250\"}";
        return "{\"count\":" + payments.Length + ",\"_embedded\":{\"payments\":[" + string.Join(",", payments)
            + "]},\"_links\":{\"next\":" + next + "}}";
    }

    /// <summary>Builds the answer of the list of enabled methods.</summary>
    /// <param name="ids">The ids of the methods.</param>
    /// <returns>The JSON.</returns>
    public static string MethodList(params string[] ids)
    {
        var methods = ids.Select(id => "{\"resource\":\"method\",\"id\":\"" + id + "\"}");
        return "{\"count\":" + ids.Length + ",\"_embedded\":{\"methods\":[" + string.Join(",", methods) + "]}}";
    }

    /// <summary>Builds an error answer the way Mollie writes it, with a detail the plugin must never repeat.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="title">The title.</param>
    /// <returns>The JSON.</returns>
    public static string Error(int status, string title)
    {
        return "{\"status\":" + status + ",\"title\":\"" + title + "\",\"detail\":\"" + Detail + "\",\"_links\":{}}";
    }

    /// <summary>Builds an amount member, or nothing when there is no value.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="value">The amount as decimal text, or <see langword="null"/>.</param>
    /// <param name="currency">The alphabetic currency code.</param>
    /// <returns>The member as JSON, or <see langword="null"/>.</returns>
    private static string? Money(string name, string? value, string currency)
    {
        return value is null
            ? null
            : "\"" + name + "\":{\"currency\":\"" + currency + "\",\"value\":\"" + value + "\"}";
    }

    /// <summary>Adds a member to a list unless it is <see langword="null"/>.</summary>
    /// <param name="members">The members built so far.</param>
    /// <param name="member">The member, or <see langword="null"/>.</param>
    private static void AddIfPresent(List<string> members, string? member)
    {
        if (member is not null)
        {
            members.Add(member);
        }
    }

    /// <summary>Adds a text member to a list unless the text is <see langword="null"/>.</summary>
    /// <param name="members">The members built so far.</param>
    /// <param name="name">The member name.</param>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    private static void AddText(List<string> members, string name, string? value)
    {
        if (value is not null)
        {
            members.Add("\"" + name + "\":\"" + value + "\"");
        }
    }
}
