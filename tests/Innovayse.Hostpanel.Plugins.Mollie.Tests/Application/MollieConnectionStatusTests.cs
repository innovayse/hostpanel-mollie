using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// The status the admin's Test Connection reads: it makes a real authenticated call, so a wrong key never shows as
/// healthy, it lists the enabled methods, and no detail repeats a key or a vendor text.
/// </summary>
public sealed class MollieConnectionStatusTests
{
    /// <summary>Reads the status of a harness through the SDK interface the host uses.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The report.</returns>
    private static Task<PluginStatusReport> StatusOfAsync(GatewayHarness harness)
    {
        return ((IPluginStatus)harness.Gateway).GetStatusAsync(CancellationToken.None);
    }

    /// <summary>A key Mollie accepts is healthy, names the enabled methods and is sent as the key of the
    /// mode.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AcceptedKey_IsHealthyAndListsTheMethods()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, MollieSamples.MethodList(
                "ideal", "creditcard"));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Contains("ideal, creditcard", report.Detail, StringComparison.Ordinal);
        Assert.Contains("test API key", report.Detail, StringComparison.Ordinal);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, sent.Headers["Authorization"]);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A profile with many methods is shown as a count.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ManyMethods_AreShownAsACount()
    {
        var harness = new GatewayHarness();
        var ids = Enumerable.Range(1, 12).Select(i => "method" + new string((char)('a' + i), 1)).ToArray();
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, MollieSamples.MethodList(ids));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Contains("12 methods", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A profile with no enabled method is degraded: a payer would have nothing to pay with.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_NoEnabledMethod_IsDegraded()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, MollieSamples.MethodList());

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Degraded, report.Health);
    }

    /// <summary>The live mode asks with the live key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_LiveMode_UsesTheLiveKey()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.Mode] = "live" });
        harness.Handler.Reply(
            HttpMethod.Get, MollieSamples.MethodsPath, HttpStatusCode.OK, MollieSamples.MethodList("ideal"));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Contains("live API key", report.Detail, StringComparison.Ordinal);
        Assert.Equal(
            "Bearer " + GatewayHarness.LiveApiKey, Assert.Single(harness.Handler.Requests).Headers["Authorization"]);
    }

    /// <summary>A refused key is unavailable, and the detail repeats no key and no vendor text.</summary>
    /// <param name="httpStatus">The status Mollie answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task GetStatusAsync_RefusedKey_IsUnavailableWithoutLeaking(int httpStatus)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.MethodsPath,
            (HttpStatusCode)httpStatus,
            MollieSamples.Error(httpStatus, "Unauthorized Request"));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(MollieSamples.Detail, report.Detail, StringComparison.Ordinal);
    }

    /// <summary>Any other failure is unavailable too, without the vendor text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_Outage_IsUnavailable()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MollieSamples.MethodsPath,
            HttpStatusCode.ServiceUnavailable,
            MollieSamples.Error(503, "Service Unavailable"));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.DoesNotContain(MollieSamples.Detail, report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A missing, empty or mismatched setting is unavailable and names the setting, and no call is
    /// made.</summary>
    /// <param name="key">The setting to change.</param>
    /// <param name="value">The value to give it, or <see langword="null"/> to remove it.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(MollieConfigKeys.TestApiKey, null)]
    [InlineData(MollieConfigKeys.TestApiKey, GatewayHarness.LiveApiKey)]
    [InlineData(MollieConfigKeys.Mode, null)]
    [InlineData(MollieConfigKeys.Mode, "production")]
    [InlineData(MollieConfigKeys.Currency, null)]
    public async Task GetStatusAsync_BadSetting_IsUnavailableWithoutACall(string key, string? value)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [key] = value });

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains(key, report.Detail, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }
}
