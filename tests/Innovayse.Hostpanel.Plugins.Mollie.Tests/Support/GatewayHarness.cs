using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>A gateway wired to the fake Mollie with test-mode settings, ready for one test.</summary>
internal sealed class GatewayHarness
{
    /// <summary>The test API key every harness is configured with; tests assert it never leaks.</summary>
    public const string TestApiKey = "test_SyntheticKeyValue123";

    /// <summary>The live API key every harness is configured with; tests assert it never leaks.</summary>
    public const string LiveApiKey = "live_SyntheticKeyValue456";

    /// <summary>The webhook address every harness is configured with.</summary>
    public const string WebhookUrl = "https://panel.example.test/api/plugins/mollie/callback/webhook";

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
            [Key(MollieConfigKeys.WebhookUrl)] = WebhookUrl,
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Gateway = new MolliePaymentGateway(configuration, NullLogger<MolliePaymentGateway>.Instance, new HttpClient(Handler));
    }

    /// <summary>Gets the fake Mollie the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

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
