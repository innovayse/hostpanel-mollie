using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>A gateway wired to the fake Mollie with test-mode settings, ready for one test.</summary>
internal sealed class GatewayHarness
{
    /// <summary>The test API key every harness is configured with; tests assert it never leaks.</summary>
    public const string TestApiKey = "test_SyntheticKeyValue123";

    /// <summary>The live API key every harness is configured with; tests assert it never leaks.</summary>
    public const string LiveApiKey = "live_SyntheticKeyValue456";

    /// <summary>Initializes the harness.</summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(MollieConfigKeys.TestApiKey)] = TestApiKey,
            [Key(MollieConfigKeys.LiveApiKey)] = LiveApiKey,
            [Key(MollieConfigKeys.Mode)] = "test",
            [Key(MollieConfigKeys.Currency)] = "EUR",
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Gateway = new MolliePaymentGateway(
            configuration, Logger, new HttpClient(Handler), Store);
    }

    /// <summary>Gets the logger the gateway writes to; it keeps every line for the tests.</summary>
    public RecordingLogger<MolliePaymentGateway> Logger { get; } = new();

    /// <summary>Gets the fake Mollie the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the plugin store the gateway keeps its customers and default methods in.</summary>
    public FakePluginStore Store { get; } = new();

    /// <summary>Gets the gateway under test.</summary>
    public MolliePaymentGateway Gateway { get; }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{MolliePaymentGateway.PluginId}:{name}";
    }
}
