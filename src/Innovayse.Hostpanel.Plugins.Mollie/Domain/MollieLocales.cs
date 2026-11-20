namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>Maps the host's two-letter payment page language to the locale Mollie's checkout page accepts.</summary>
internal static class MollieLocales
{
    /// <summary>The locales Mollie documents for the checkout page, by two-letter language.</summary>
    private static readonly Dictionary<string, string> ByLanguage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ca"] = "ca_ES",
        ["da"] = "da_DK",
        ["de"] = "de_DE",
        ["en"] = "en_US",
        ["es"] = "es_ES",
        ["fi"] = "fi_FI",
        ["fr"] = "fr_FR",
        ["hu"] = "hu_HU",
        ["is"] = "is_IS",
        ["it"] = "it_IT",
        ["lt"] = "lt_LT",
        ["lv"] = "lv_LV",
        ["nb"] = "nb_NO",
        ["nl"] = "nl_NL",
        ["no"] = "nb_NO",
        ["pl"] = "pl_PL",
        ["pt"] = "pt_PT",
        ["sv"] = "sv_SE",
    };

    /// <summary>Resolves a language to a Mollie locale.</summary>
    /// <param name="language">The two-letter language of the payment instruction; may be
    /// <see langword="null"/>.</param>
    /// <returns>The locale, or <see langword="null"/> when Mollie has none for the language (Mollie then picks one
    /// itself).</returns>
    public static string? Resolve(string? language)
    {
        return language is not null && ByLanguage.TryGetValue(language, out var locale) ? locale : null;
    }
}
