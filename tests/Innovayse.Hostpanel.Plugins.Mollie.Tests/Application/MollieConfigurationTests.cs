using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>How the settings of the plugin choose the key, the currency and what is required.</summary>
public class MollieConfigurationTests
{
    /// <summary>The mode decides which key authorises the calls.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <param name="expectedKey">The key the call must carry.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", GatewayHarness.TestApiKey)]
    [InlineData("live", GatewayHarness.LiveApiKey)]
    [InlineData("LIVE", GatewayHarness.LiveApiKey)]
    public async Task Mode_ChoosesTheKey(string? mode, string expectedKey)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Mode] = mode });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open"));

        await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.All(harness.Handler.Requests, r => Assert.Equal("Bearer " + expectedKey, r.Headers["Authorization"]));
    }

    /// <summary>An empty mode is refused like a wrong one, so a half-configured plugin never guesses.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Mode_Empty_IsRefused(string? mode)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Mode] = mode });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A mode that is neither test nor live is refused instead of guessed, so live money is never reached by a
    /// typo.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Mode_RefusesAnUnknownValue()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Mode] = "production" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The key of the active mode is required before anything is sent; the other key is not.</summary>
    /// <param name="mode">The active mode.</param>
    /// <param name="missingKey">The setting to remove.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", MollieConfigKeys.TestApiKey)]
    [InlineData("live", MollieConfigKeys.LiveApiKey)]
    public async Task ApiKey_IsRequiredForTheActiveMode(string mode, string missingKey)
    {
        var harness = new GatewayHarness(
            new Dictionary<string, string?> { [MollieConfigKeys.Mode] = mode, [missingKey] = null });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Contains(missingKey, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The key of the inactive mode may be absent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ApiKey_OfTheOtherModeMayBeAbsent()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.LiveApiKey] = null });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open"));

        await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>A live key saved for test mode (or the reverse) is refused before any call, and the message does not
    /// repeat the key.</summary>
    /// <param name="mode">The active mode.</param>
    /// <param name="setting">The setting that holds the wrong key.</param>
    /// <param name="wrongKey">The key of the other kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", MollieConfigKeys.TestApiKey, GatewayHarness.LiveApiKey)]
    [InlineData("live", MollieConfigKeys.LiveApiKey, GatewayHarness.TestApiKey)]
    public async Task ApiKey_MustBelongToTheMode(string mode, string setting, string wrongKey)
    {
        var harness = new GatewayHarness(
            new Dictionary<string, string?> { [MollieConfigKeys.Mode] = mode, [setting] = wrongKey });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None));

        Assert.Contains(setting, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(wrongKey, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A key pasted with spaces or a line break around it is trimmed before it is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ApiKey_IsTrimmed()
    {
        var harness = new GatewayHarness(
            new Dictionary<string,
            string?> { [MollieConfigKeys.TestApiKey] = "  " + GatewayHarness.TestApiKey + "\n" });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open"));

        await harness.Gateway.GetStatusAsync(MollieSamples.PaymentId, CancellationToken.None);

        Assert.Equal(
            "Bearer " + GatewayHarness.TestApiKey, Assert.Single(harness.Handler.Requests).Headers["Authorization"]);
    }

    /// <summary>The currency setting decides the numeric code the host compares invoices against.</summary>
    /// <param name="alpha">The currency setting.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData("USD", "840")]
    [InlineData("eur", "978")]
    public void CurrencyCode_FollowsTheSetting(string? alpha, string numeric)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = alpha });

        Assert.Equal(numeric, harness.Gateway.CurrencyCode);
    }

    /// <summary>An empty currency is refused like a wrong one: there is no silent default currency.</summary>
    /// <param name="alpha">The currency setting.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CurrencyCode_RefusesAnEmptySetting(string? alpha)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = alpha });

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }

    /// <summary>Every currency Mollie settles in is accepted whatever the default is, and one it does not settle in
    /// is not.</summary>
    [Fact]
    public void AcceptsCurrency_IsTrueForEveryMollieCurrencyAndFalseForOthers()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = "GBP" });
        IPaymentPlugin plugin = harness.Gateway;

        Assert.True(plugin.AcceptsCurrency("826"));
        Assert.True(plugin.AcceptsCurrency("978"));
        Assert.True(plugin.AcceptsCurrency("392"));
        Assert.False(plugin.AcceptsCurrency("051"));
        Assert.False(plugin.AcceptsCurrency(string.Empty));
    }

    /// <summary>The currency question never throws, so the host can list the gateway before it is configured.</summary>
    [Fact]
    public void AcceptsCurrency_WithNoCurrencySetting_DoesNotThrow()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = null });
        IPaymentPlugin plugin = harness.Gateway;

        Assert.True(plugin.AcceptsCurrency("978"));
    }

    /// <summary>A currency Mollie does not settle in is refused when the plugin is used.</summary>
    [Fact]
    public void CurrencyCode_RefusesAnUnsupportedCurrency()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Currency] = "AMD" });

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }

    /// <summary>The plugin id matches the manifest id, which is also the middle segment of every setting key.</summary>
    [Fact]
    public void PluginId_IsMollie()
    {
        Assert.Equal("mollie", MolliePaymentGateway.PluginId);
    }
}
