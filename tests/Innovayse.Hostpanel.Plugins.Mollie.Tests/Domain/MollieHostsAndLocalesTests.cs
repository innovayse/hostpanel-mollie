using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The Mollie address check and the language to locale table.</summary>
public class MollieHostsAndLocalesTests
{
    /// <summary>Only an https address on mollie.com or a subdomain counts as Mollie's.</summary>
    /// <param name="url">The address.</param>
    /// <param name="expected">Whether it is Mollie's.</param>
    [Theory]
    [InlineData("https://www.mollie.com/checkout/select-method/abc", true)]
    [InlineData("https://mollie.com/x", true)]
    [InlineData("http://www.mollie.com/x", false)]
    [InlineData("https://evil-mollie.com/x", false)]
    [InlineData("https://mollie.com.evil.test/x", false)]
    [InlineData("not a url", false)]
    [InlineData(null, false)]
    public void IsMollieHttpsUrl_AcceptsOnlyMollieAddresses(string? url, bool expected)
    {
        Assert.Equal(expected, MollieHosts.IsMollieHttpsUrl(url));
    }

    /// <summary>A language Mollie has a locale for is mapped, any other leaves the choice to Mollie.</summary>
    /// <param name="language">The two-letter language.</param>
    /// <param name="expected">The locale, or <see langword="null"/>.</param>
    [Theory]
    [InlineData("en", "en_US")]
    [InlineData("NL", "nl_NL")]
    [InlineData("no", "nb_NO")]
    [InlineData("hy", null)]
    [InlineData(null, null)]
    public void Resolve_MapsALanguageToALocale(string? language, string? expected)
    {
        Assert.Equal(expected, MollieLocales.Resolve(language));
    }
}
