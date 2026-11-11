namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>Reads Mollie's lower-case status words into this plugin's enums.</summary>
internal static class MollieWire
{
    /// <summary>
    /// Reads a status word such as <c>paid</c> into the enum member named <c>Paid</c>. A word that is empty, holds
    /// anything but letters or is not a member answers <paramref name="unknown"/>, so a status Mollie adds later never
    /// throws and never counts as success.
    /// </summary>
    /// <typeparam name="TEnum">The status enum.</typeparam>
    /// <param name="raw">The status word as Mollie sent it; may be <see langword="null"/>.</param>
    /// <param name="unknown">The member to answer for a word that is not understood.</param>
    /// <returns>The member that names the word, or <paramref name="unknown"/>.</returns>
    public static TEnum Parse<TEnum>(string? raw, TEnum unknown)
        where TEnum : struct, Enum
    {
        // Letters only: Enum.TryParse also reads a number, a comma separated list or surrounding spaces as a
        // combination of members.
        if (string.IsNullOrEmpty(raw) || !raw.All(char.IsAsciiLetter))
        {
            return unknown;
        }

        return Enum.TryParse(raw, true, out TEnum value) && Enum.IsDefined(value) ? value : unknown;
    }
}
