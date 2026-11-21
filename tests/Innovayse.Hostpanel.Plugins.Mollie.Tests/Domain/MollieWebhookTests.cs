using System.Text;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The webhook rules: the address a payment is told to call and the payment id read from the form.</summary>
public sealed class MollieWebhookTests
{
    /// <summary>The route is appended to an https base address, with exactly one slash between them.</summary>
    /// <param name="baseUrl">The callback base address.</param>
    [Theory]
    [InlineData("https://panel.example.test/callback")]
    [InlineData("https://panel.example.test/callback/")]
    public void UrlFor_AppendsTheRouteToAnHttpsBase(string baseUrl)
    {
        Assert.Equal("https://panel.example.test/callback/webhook", MollieWebhook.UrlFor(baseUrl));
    }

    /// <summary>A missing base, a base that is not absolute and a base that is not https give no address.</summary>
    /// <param name="baseUrl">The callback base address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/callback")]
    [InlineData("http://panel.example.test/callback")]
    public void UrlFor_GivesNothingForAnUnusableBase(string? baseUrl)
    {
        Assert.Null(MollieWebhook.UrlFor(baseUrl));
    }

    /// <summary>The payment id is read from the form Mollie posts, whatever else the form holds.</summary>
    /// <param name="form">The posted form.</param>
    [Theory]
    [InlineData("id=tr_7UhSN1zuXS")]
    [InlineData("other=1&id=tr_7UhSN1zuXS")]
    [InlineData("id=tr_7UhSN1zuXS&other=1")]
    public void ReadPaymentId_FindsTheIdField(string form)
    {
        Assert.Equal("tr_7UhSN1zuXS", MollieWebhook.ReadPaymentId(Encoding.UTF8.GetBytes(form)));
    }

    /// <summary>A body without a field that is a payment id gives nothing, so nothing is asked of the host.</summary>
    /// <param name="form">The posted form.</param>
    [Theory]
    [InlineData("")]
    [InlineData("id=")]
    [InlineData("id=ord_123")]
    [InlineData("id=cst_123")]
    [InlineData("id=tr_")]
    [InlineData("id=tr_ab%2Fcd")]
    [InlineData("id=tr_ab/../cd")]
    [InlineData("ID=tr_7UhSN1zuXS")]
    [InlineData("=tr_7UhSN1zuXS")]
    [InlineData("tr_7UhSN1zuXS")]
    [InlineData("{\"id\":\"tr_7UhSN1zuXS\"}")]
    public void ReadPaymentId_GivesNothingWithoutAPaymentId(string form)
    {
        Assert.Null(MollieWebhook.ReadPaymentId(Encoding.UTF8.GetBytes(form)));
    }
}
