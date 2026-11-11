using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The shape check of a payment id that arrives from outside.</summary>
public class MolliePaymentIdsTests
{
    /// <summary>Only <c>tr_</c> followed by ASCII letters and digits is a payment id.</summary>
    /// <param name="value">The text.</param>
    /// <param name="expected">Whether it is a payment id.</param>
    [Theory]
    [InlineData("tr_7UhSN1zuXS", true)]
    [InlineData("tr_", false)]
    [InlineData("re_7UhSN1zuXS", false)]
    [InlineData("tr_../v2/payments", false)]
    [InlineData("tr_abc def", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsPaymentId_AcceptsOnlyTheShapeOfAnId(string? value, bool expected)
    {
        Assert.Equal(expected, MolliePaymentIds.IsPaymentId(value));
    }

    /// <summary>An id longer than the limit is refused.</summary>
    [Fact]
    public void IsPaymentId_RefusesAnOverlongId()
    {
        Assert.False(MolliePaymentIds.IsPaymentId("tr_" + new string('a', 80)));
    }
}
