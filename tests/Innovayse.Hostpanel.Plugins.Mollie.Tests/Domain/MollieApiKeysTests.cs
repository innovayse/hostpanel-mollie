using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Domain;

/// <summary>The shape of test and live API keys.</summary>
public class MollieApiKeysTests
{
    /// <summary>A key belongs to a mode only when it starts with that mode's prefix and holds more.</summary>
    /// <param name="modeName">The mode, by name.</param>
    /// <param name="key">The key.</param>
    /// <param name="expected">Whether it matches.</param>
    [Theory]
    [InlineData(nameof(MollieMode.Test), "test_abc123", true)]
    [InlineData(nameof(MollieMode.Live), "live_abc123", true)]
    [InlineData(nameof(MollieMode.Test), "live_abc123", false)]
    [InlineData(nameof(MollieMode.Live), "test_abc123", false)]
    [InlineData(nameof(MollieMode.Test), "test_", false)]
    [InlineData(nameof(MollieMode.Live), "abc123", false)]
    public void Matches_ComparesThePrefixWithTheMode(string modeName, string key, bool expected)
    {
        Assert.Equal(expected, MollieApiKeys.Matches(Enum.Parse<MollieMode>(modeName), key));
    }

    /// <summary>An undefined mode has no prefix.</summary>
    [Fact]
    public void Prefix_RefusesAnUndefinedMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MollieApiKeys.Prefix((MollieMode)99));
    }
}
