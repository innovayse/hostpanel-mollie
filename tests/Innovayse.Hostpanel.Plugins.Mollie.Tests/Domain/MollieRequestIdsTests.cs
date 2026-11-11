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

    /// <summary>A change to any field of the payment gives another key, so an earlier payment is never returned for it.</summary>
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
            MollieRequestIds.ForPayment("INV-1", 1050, "EUR", "https://shop.example.test/back", "https://panel.example.test/hook"),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    /// <summary>The key of a refund follows the host's refund id, and two ids that share a beginning stay apart.</summary>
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
}
