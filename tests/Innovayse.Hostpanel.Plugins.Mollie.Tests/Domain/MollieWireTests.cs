using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>Reading Mollie's status words into enums.</summary>
public class MollieWireTests
{
    /// <summary>Lower-case words map to the PascalCase members.</summary>
    /// <param name="raw">The word Mollie sent.</param>
    /// <param name="expectedName">The name of the member it names; a name, because the enum is internal and a public
    /// test cannot take it as a parameter.</param>
    [Theory]
    [InlineData("open", nameof(MolliePaymentStatus.Open))]
    [InlineData("paid", nameof(MolliePaymentStatus.Paid))]
    [InlineData("canceled", nameof(MolliePaymentStatus.Canceled))]
    [InlineData("AUTHORIZED", nameof(MolliePaymentStatus.Authorized))]
    public void Parse_MapsAStatusWord(string raw, string expectedName)
    {
        Assert.Equal(Enum.Parse<MolliePaymentStatus>(expectedName), MollieWire.Parse(raw, MolliePaymentStatus.Unknown));
    }

    /// <summary>A word that is missing, new, numeric or a list is unknown, so it can never count as success.</summary>
    /// <param name="raw">The word.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("something_new")]
    [InlineData("8")]
    [InlineData("paid,open")]
    [InlineData("Authorized,Pending")]
    [InlineData(" paid")]
    [InlineData("paid ")]
    public void Parse_ReturnsUnknownForAnythingElse(string? raw)
    {
        Assert.Equal(MolliePaymentStatus.Unknown, MollieWire.Parse(raw, MolliePaymentStatus.Unknown));
    }

    /// <summary>The refund status words map too.</summary>
    [Fact]
    public void Parse_MapsRefundStatuses()
    {
        Assert.Equal(MollieRefundStatus.Queued, MollieWire.Parse("queued", MollieRefundStatus.Unknown));
        Assert.Equal(MollieRefundStatus.Canceled, MollieWire.Parse("canceled", MollieRefundStatus.Unknown));
    }
}
