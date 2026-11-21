using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The idempotency keys: stable where a retry must repeat, different where a request differs.</summary>
public class MollieRequestIdsTests
{
    /// <summary>The same payment request always gives the same key.</summary>
    [Fact]
    public void ForPayment_IsStableForTheSameRequest()
    {
        var first = MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", null);
        var second = MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", null);

        Assert.Equal(first, second);
        Assert.StartsWith("hostpanel-payment-", first, StringComparison.Ordinal);
    }

    /// <summary>
    /// The key is pinned to the digest it had before the webhook existed, so a retry across an upgrade reuses the key
    /// and never creates a second payment.
    /// </summary>
    [Fact]
    public void ForPayment_KeepsTheDigestOfEarlierReleases()
    {
        Assert.Equal(
            "hostpanel-payment-a671d26c63f45d46ebeb636bc9ea48a60268e1da200f33f9ad25dc726fa02b51",
            MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", null));
    }

    /// <summary>
    /// A change to any field of the payment, the customer included, gives another key, so an earlier payment is never
    /// returned for it.
    /// </summary>
    [Fact]
    public void ForPayment_ChangesWithEveryField()
    {
        var keys = new[]
        {
            MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", null),
            MollieRequestIds.ForPayment("INV-2", 1050, "EUR", "https://shop.example.test/back", null),
            MollieRequestIds.ForPayment("INV-1", 1051, "EUR", "https://shop.example.test/back", null),
            MollieRequestIds.ForPayment("INV-1", 1050, "USD", "https://shop.example.test/back", null),
            MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/other", null),
            MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", "cst_8wmqcHMN4U"),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    /// <summary>The key of a refund follows the host's refund id, and two ids that share a beginning stay
    /// apart.</summary>
    [Fact]
    public void ForRefund_FollowsTheHostRefundId()
    {
        Assert.Equal(MollieRequestIds.ForRefund("abc"), MollieRequestIds.ForRefund("abc"));
        Assert.NotEqual(MollieRequestIds.ForRefund("abc"), MollieRequestIds.ForRefund("abd"));
        Assert.StartsWith("hostpanel-refund-", MollieRequestIds.ForRefund("abc"), StringComparison.Ordinal);
    }

    /// <summary>Without a host refund id every call gets a new key.</summary>
    [Fact]
    public void ForRefund_WithoutAnIdIsNewEveryTime()
    {
        Assert.NotEqual(MollieRequestIds.ForRefund(), MollieRequestIds.ForRefund());
    }

    /// <summary>A blank refund id is refused, since a key built from nothing would protect nothing.</summary>
    /// <param name="refundId">The blank id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ForRefund_RefusesABlankId(string refundId)
    {
        Assert.Throws<ArgumentException>(() => MollieRequestIds.ForRefund(refundId));
    }

    /// <summary>The key of a customer follows the client reference, and two references stay apart.</summary>
    [Fact]
    public void ForCustomer_FollowsTheClientReference()
    {
        Assert.Equal(MollieRequestIds.ForCustomer("client-1"), MollieRequestIds.ForCustomer("client-1"));
        Assert.NotEqual(MollieRequestIds.ForCustomer("client-1"), MollieRequestIds.ForCustomer("client-2"));
        Assert.StartsWith("hostpanel-customer-", MollieRequestIds.ForCustomer("client-1"), StringComparison.Ordinal);
    }

    /// <summary>The key of a stored charge follows the host's idempotency key, and two keys stay apart.</summary>
    [Fact]
    public void ForCharge_FollowsTheIdempotencyKey()
    {
        Assert.Equal(MollieRequestIds.ForCharge("attempt-1"), MollieRequestIds.ForCharge("attempt-1"));
        Assert.NotEqual(MollieRequestIds.ForCharge("attempt-1"), MollieRequestIds.ForCharge("attempt-2"));
        Assert.StartsWith("hostpanel-charge-", MollieRequestIds.ForCharge("attempt-1"), StringComparison.Ordinal);
    }

    /// <summary>A blank client reference or idempotency key has no key.</summary>
    /// <param name="blank">The blank text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ForCustomerAndForCharge_RefuseABlankText(string blank)
    {
        Assert.Throws<ArgumentException>(() => MollieRequestIds.ForCustomer(blank));
        Assert.Throws<ArgumentException>(() => MollieRequestIds.ForCharge(blank));
    }

    /// <summary>Every session that stores a method gets a new key.</summary>
    [Fact]
    public void ForSaveMethod_IsNewOnEveryCall()
    {
        Assert.NotEqual(MollieRequestIds.ForSaveMethod(), MollieRequestIds.ForSaveMethod());
        Assert.StartsWith("hostpanel-savemethod-", MollieRequestIds.ForSaveMethod(), StringComparison.Ordinal);
    }
}
