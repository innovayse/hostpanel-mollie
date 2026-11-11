using System.Text;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Webhooks;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Infrastructure.Webhooks;

/// <summary>Reading the payment id out of the form Mollie posts.</summary>
public class MollieWebhookParserTests
{
    /// <summary>Reads the id from a body written as text.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    private static string? Parse(string body)
    {
        return MollieWebhookParser.ParsePaymentId(Encoding.UTF8.GetBytes(body));
    }

    /// <summary>The id field of a form is read, also among other fields and when percent encoded.</summary>
    /// <param name="body">The form body.</param>
    [Theory]
    [InlineData("id=tr_7UhSN1zuXS")]
    [InlineData("other=1&id=tr_7UhSN1zuXS&more=2")]
    [InlineData("id=tr%5F7UhSN1zuXS")]
    public void ParsePaymentId_ReadsTheIdField(string body)
    {
        Assert.Equal("tr_7UhSN1zuXS", Parse(body));
    }

    /// <summary>A body without a usable id gives nothing: empty, no id field, a foreign id or an id shaped like a path.</summary>
    /// <param name="body">The form body.</param>
    [Theory]
    [InlineData("")]
    [InlineData("name=tr_7UhSN1zuXS")]
    [InlineData("id=")]
    [InlineData("id=re_7UhSN1zuXS")]
    [InlineData("id=tr_..%2F..%2Fx")]
    [InlineData("{\"id\":\"tr_7UhSN1zuXS\"}")]
    public void ParsePaymentId_ReturnsNullForAnythingElse(string body)
    {
        Assert.Null(Parse(body));
    }
}
