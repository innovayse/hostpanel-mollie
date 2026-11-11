namespace Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

/// <summary>
/// Which kind of Mollie API key the plugin uses, the <c>mode</c> setting. Mollie has one API host; the key decides
/// whether a payment is a test payment or a real one. Values start at 1; 0 is not a mode.
/// </summary>
internal enum MollieMode
{
    /// <summary>The test API key: payments are simulated and no real money moves.</summary>
    Test = 1,

    /// <summary>The live API key: payments are real and money moves.</summary>
    Live = 2,
}
