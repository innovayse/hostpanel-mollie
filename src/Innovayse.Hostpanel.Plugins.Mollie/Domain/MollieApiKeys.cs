using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>The shape of Mollie API keys: a test key starts with <c>test_</c> and a live key with
/// <c>live_</c>.</summary>
internal static class MollieApiKeys
{
    /// <summary>The prefix of a test API key.</summary>
    private const string TestPrefix = "test_";

    /// <summary>The prefix of a live API key.</summary>
    private const string LivePrefix = "live_";

    /// <summary>Gets the prefix a key of a mode starts with.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The prefix.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string Prefix(MollieMode mode)
    {
        return mode switch
        {
            MollieMode.Test => TestPrefix,
            MollieMode.Live => LivePrefix,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Mollie mode."),
        };
    }

    /// <summary>
    /// Tells whether a key belongs to a mode. A live key in test mode, or the other way round, is a mistake that would
    /// send real money through a payment meant as a test, so it is refused before any call.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="key">The API key; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the key starts with the prefix of the mode and has something after
    /// it.</returns>
    public static bool Matches(MollieMode mode, string key)
    {
        var prefix = Prefix(mode);
        return key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal);
    }
}
