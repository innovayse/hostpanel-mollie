            .Where(IsPlainMethodId)
            .ToList() ?? [];using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v2/methods</c>: the methods enabled for the profile of the API key.</summary>
/// <param name="Embedded">The enabled methods.</param>
internal sealed record MollieMethodListWire(
    [property: JsonPropertyName("_embedded")] MollieMethodEmbeddedWire? Embedded)
{
    /// <summary>The longest method id the plugin repeats in a report; a longer one is not a method id.</summary>
    private const int MaxIdLength = 32;

    /// <summary>Reads the ids of the enabled methods.</summary>
    /// <returns>
    /// The ids that are plain method ids, in the order Mollie gave them; empty when the answer holds none.
    /// </returns>
    public IReadOnlyList<string> ToIds()
    {
        return Embedded?.Methods?
            .Select(m => m.Id)
            .OfType<string>()
            .Where(IsPlainMethodId)
            .ToList() ?? [];
    }

    /// <summary>Tells whether a text is a plain method id: lower case letters, digits and underscores.</summary>
    /// <param name="id">The text.</param>
    /// <returns><see langword="true"/> for 1 to 32 such characters.</returns>
    private static bool IsPlainMethodId(string id)
    {
        return id.Length is > 0 and <= MaxIdLength
            && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_');
    }
}
