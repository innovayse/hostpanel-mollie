namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

/// <summary>The Mollie Payments API v2 endpoints this plugin calls.</summary>
internal static class MollieEndpoints
{
    /// <summary>The one API host; the API key decides between test and live.</summary>
    public const string BaseAddress = "https://api.mollie.com";

    /// <summary>The payments collection: create a payment.</summary>
    public const string Payments = "/v2/payments";

    /// <summary>The most refunds one list call asks for, which is the most Mollie returns.</summary>
    private const int RefundListLimit = 250;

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

    /// <summary>Gets the path and query that list the refunds of one payment.</summary>
    /// <param name="paymentId">The Mollie payment id; escaped so it can never change the path.</param>
    /// <returns>The path with the page size.</returns>
    public static string RefundList(string paymentId)
    {
        return $"{Refunds(paymentId)}?limit={RefundListLimit}";
    }
}
