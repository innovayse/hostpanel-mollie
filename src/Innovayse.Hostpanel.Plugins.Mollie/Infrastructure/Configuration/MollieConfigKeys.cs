namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class MollieConfigKeys
{
    /// <summary>The Mollie test API key, used in test mode; stored encrypted by the host.</summary>
    public const string TestApiKey = "test_api_key";

    /// <summary>The Mollie live API key, used in live mode; stored encrypted by the host.</summary>
    public const string LiveApiKey = "live_api_key";

    /// <summary>The mode, <c>test</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in.</summary>
    public const string Currency = "currency";

    /// <summary>The public https address of the panel's webhook route, which Mollie notifies on each payment.</summary>
    public const string WebhookUrl = "webhook_url";
}
