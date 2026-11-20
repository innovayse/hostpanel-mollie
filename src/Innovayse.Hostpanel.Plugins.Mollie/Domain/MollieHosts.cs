namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>Recognises addresses that belong to Mollie, so a plugin never redirects a payer to a foreign one.</summary>
internal static class MollieHosts
{
    /// <summary>The registrable domain every Mollie checkout address lives under.</summary>
    private const string Domain = "mollie.com";

    /// <summary>Tells whether an address is an <c>https</c> URL on <c>mollie.com</c> or one of its
    /// subdomains.</summary>
    /// <param name="url">The address to check; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is a Mollie https address.</returns>
    public static bool IsMollieHttpsUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals(Domain, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + Domain, StringComparison.OrdinalIgnoreCase));
    }
}
