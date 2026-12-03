using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The ids the plugin keeps or puts in a path: a prefix and plain letters and digits, nothing else.</summary>
public sealed class MollieIdentifiersTests
{
    /// <summary>A customer id is the prefix and letters and digits.</summary>
    /// <param name="id">The text.</param>
    [Theory]
    [InlineData("cst_8wmqcHMN4U")]
    [InlineData("cst_1")]
    public void IsCustomerId_PlainId_IsTrue(string id)
    {
        Assert.True(MollieIdentifiers.IsCustomerId(id));
    }

    /// <summary>A text that is empty, has another prefix, holds a character that changes a path or is too long is not
    /// a customer id.</summary>
    /// <param name="id">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("cst_")]
    [InlineData("mdt_h3gAaD5zP")]
    [InlineData("cst_a/b")]
    [InlineData("cst_a b")]
    [InlineData("cst_../x")]
    [InlineData("cst_ä")]
    public void IsCustomerId_AnythingElse_IsFalse(string? id)
    {
        Assert.False(MollieIdentifiers.IsCustomerId(id));
    }

    /// <summary>A refund id is the prefix and letters and digits, and nothing else is one.</summary>
    /// <param name="id">The text.</param>
    /// <param name="expected">Whether it is a refund id.</param>
    [Theory]
    [InlineData("re_4qqhO89gsT", true)]
    [InlineData("re_", false)]
    [InlineData("tr_4qqhO89gsT", false)]
    [InlineData("re_a/b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsRefundId_AcceptsOnlyThePrefixAndPlainCharacters(string? id, bool expected)
    {
        Assert.Equal(expected, MollieIdentifiers.IsRefundId(id));
    }

    /// <summary>A mandate id is the prefix and letters and digits.</summary>
    /// <param name="id">The text.</param>
    [Theory]
    [InlineData("mdt_h3gAaD5zP")]
    [InlineData("mdt_1")]
    public void IsMandateId_PlainId_IsTrue(string id)
    {
        Assert.True(MollieIdentifiers.IsMandateId(id));
    }

    /// <summary>A text that is empty, has another prefix or holds a character that changes a path is not a mandate id.
    /// </summary>
    /// <param name="id">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("mdt_")]
    [InlineData("cst_8wmqcHMN4U")]
    [InlineData("mdt_a?b")]
    public void IsMandateId_AnythingElse_IsFalse(string? id)
    {
        Assert.False(MollieIdentifiers.IsMandateId(id));
    }

    /// <summary>An id longer than the limit is refused, and one of exactly the limit is accepted.</summary>
    [Fact]
    public void Ids_LengthLimit_IsEnforced()
    {
        var longest = "cst_" + new string('a', 60);
        var tooLong = "cst_" + new string('a', 61);

        Assert.True(MollieIdentifiers.IsCustomerId(longest));
        Assert.False(MollieIdentifiers.IsCustomerId(tooLong));
    }
}
