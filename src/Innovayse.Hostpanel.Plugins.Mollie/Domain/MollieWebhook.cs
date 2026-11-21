using System.Text;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>
/// The rules of Mollie's payment webhook: the route the plugin declares for it, the address a payment is told to call,
/// and how the payment id is read from what Mollie posts. Mollie signs nothing and posts only the id of the payment, so
/// what arrives is a hint at most: the payment is always read from Mollie again before anything is decided.
/// </summary>
internal static class MollieWebhook
{
    /// <summary>The route of the webhook under the callback base address, as <c>plugin.json</c> declares it.</summary>
    public const string Route = "/webhook";

    /// <summary>The name of the one form field Mollie posts.</summary>
    private const string IdField = "id";

    /// <summary>The character that starts the value of a form field.</summary>
    private const char ValueSeparator = '=';

    /// <summary>The character that separates the fields of a form.</summary>
    private const char FieldSeparator = '&';

    /// <summary>Builds the address a payment is told to notify.</summary>
    /// <param name="callbackBaseUrl">
    /// The public base address under which the host serves the plugin's callbacks, or <see langword="null"/> when the
    /// host does not give one.
    /// </param>
    /// <returns>
    /// The base address with the route appended, or <see langword="null"/> when there is no base or it is not an
    /// absolute https address; the payment is then created without a webhook and the host's polling settles it.
    /// </returns>
    public static string? UrlFor(string? callbackBaseUrl)
    {
        return Uri.TryCreate(callbackBaseUrl, UriKind.Absolute, out var baseUri) && baseUri.Scheme == Uri.UriSchemeHttps
            ? callbackBaseUrl!.TrimEnd('/') + Route
            : null;
    }

    /// <summary>Reads the payment id from the form Mollie posted.</summary>
    /// <param name="body">The request body, <c>id=tr_xxx</c> as a url encoded form.</param>
    /// <returns>The payment id, or <see langword="null"/> when the body holds no field that is a payment id.</returns>
    public static string? ReadPaymentId(ReadOnlySpan<byte> body)
    {
        var form = Encoding.UTF8.GetString(body);
        foreach (var field in form.Split(FieldSeparator))
        {
            var separator = field.IndexOf(ValueSeparator);
            if (separator > 0
                && string.Equals(field[..separator], IdField, StringComparison.Ordinal)
                && MollieIdentifiers.IsPaymentId(field[(separator + 1)..]))
            {
                return field[(separator + 1)..];
            }
        }

        return null;
    }
}
