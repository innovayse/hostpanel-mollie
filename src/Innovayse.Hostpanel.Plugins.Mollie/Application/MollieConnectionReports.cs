using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Turns what Mollie says about the profile of the API key into the report the admin's Test Connection shows. The
/// sentences name a mode or a method and never a key or a vendor text.
/// </summary>
internal static class MollieConnectionReports
{
    /// <summary>The most methods named in a report; a profile with more is shown as a count.</summary>
    private const int MaxListed = 10;

    /// <summary>
    /// Judges the answer to the read of the enabled methods. A key Mollie accepts is healthy; a profile with no method
    /// enabled is degraded, because a payer would have nothing to pay with.
    /// </summary>
    /// <param name="mode">The mode the plugin is configured for.</param>
    /// <param name="methods">The ids of the methods enabled for the profile.</param>
    /// <returns>The report.</returns>
    public static PluginStatusReport For(MollieMode mode, IReadOnlyList<string> methods)
    {
        var name = mode.ToString().ToLowerInvariant();
        if (methods.Count == 0)
        {
            return new PluginStatusReport(
                PluginHealth.Degraded,
                $"Mollie accepted the {name} API key, but no payment method is enabled for the profile.");
        }

        var listed = methods.Count <= MaxListed
            ? string.Join(", ", methods)
            : $"{methods.Count} methods";
        return new PluginStatusReport(
            PluginHealth.Healthy, $"Mollie accepted the {name} API key. Enabled methods: {listed}.");
    }
}
