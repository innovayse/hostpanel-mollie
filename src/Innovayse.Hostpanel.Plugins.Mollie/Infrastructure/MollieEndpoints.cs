namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

/// <summary>The Mollie Payments API v2 endpoints this plugin calls.</summary>
internal static class MollieEndpoints
{
    /// <summary>The one API host; the API key decides between test and live.</summary>
    public const string BaseAddress = "https://api.mollie.com";

    /// <summary>The payments collection: create a payment.</summary>
    public const string Payments = "/v2/payments";

    /// <summary>The customers collection: create a customer.</summary>
    public const string Customers = "/v2/customers";

    /// <summary>The methods enabled for the profile of the API key; the cheapest authenticated read.</summary>
    public const string Methods = "/v2/methods";

    /// <summary>The most items one list call asks for, which is the most Mollie returns.</summary>
    private const int ListLimit = 250;

    /// <summary>Gets the path of one payment.</summary>
    /// <param name="paymentId">The Mollie payment id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Payment(string paymentId)
    {
        return $"{Payments}/{Uri.EscapeDataString(paymentId)}";
    }

    /// <summary>Gets the path of the refunds of one payment, for creating one.</summary>
    /// <param name="paymentId">The Mollie payment id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Refunds(string paymentId)
    {
        return $"{Payment(paymentId)}/refunds";
    }

    /// <summary>Gets the path of one refund of a payment.</summary>
    /// <param name="paymentId">The Mollie payment id; escaped so it can never change the path.</param>
    /// <param name="refundId">The Mollie refund id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Refund(string paymentId, string refundId)
    {
        return $"{Refunds(paymentId)}/{Uri.EscapeDataString(refundId)}";
    }

    /// <summary>Gets the path and query that list the refunds of one payment.</summary>
    /// <param name="paymentId">The Mollie payment id; escaped so it can never change the path.</param>
    /// <returns>The path with the page size.</returns>
    public static string RefundList(string paymentId)
    {
        return $"{Refunds(paymentId)}?limit={ListLimit}";
    }

    /// <summary>Gets the path and query that list the mandates of one customer.</summary>
    /// <param name="customerId">The Mollie customer id; escaped so it can never change the path.</param>
    /// <returns>The path with the page size.</returns>
    public static string MandateList(string customerId)
    {
        return $"{Customers}/{Uri.EscapeDataString(customerId)}/mandates?limit={ListLimit}";
    }

    /// <summary>Gets the path of one mandate of a customer.</summary>
    /// <param name="customerId">The Mollie customer id; escaped so it can never change the path.</param>
    /// <param name="mandateId">The Mollie mandate id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Mandate(string customerId, string mandateId)
    {
        return $"{Customers}/{Uri.EscapeDataString(customerId)}/mandates/{Uri.EscapeDataString(mandateId)}";
    }

    /// <summary>Gets the path and query that list the payments of one customer, newest first.</summary>
    /// <param name="customerId">The Mollie customer id; escaped so it can never change the path.</param>
    /// <param name="from">The id of the payment the page starts from, or <see langword="null"/> for the first
    /// page.</param>
    /// <returns>The path with the page size and the cursor.</returns>
    public static string CustomerPayments(string customerId, string? from)
    {
        var path = $"{Customers}/{Uri.EscapeDataString(customerId)}/payments?limit={ListLimit}";
        return from is null ? path : $"{path}&from={Uri.EscapeDataString(from)}";
    }
}
