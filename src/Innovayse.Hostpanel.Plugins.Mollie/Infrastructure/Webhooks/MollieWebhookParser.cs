using System.Text;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Webhooks;

/// <summary>
/// Reads the body of a Mollie webhook. Mollie posts a form (<c>application/x-www-form-urlencoded</c>) holding only the id
/// of the payment that changed; nothing in it is trusted, the payment is fetched from Mollie to learn its state.
/// </summary>
internal static class MollieWebhookParser
{
    /// <summary>The form field that holds the payment id.</summary>
    private const string IdField = "id";

    /// <summary>Reads the payment id out of a webhook body.</summary>
    /// <param name="body">The raw body as received.</param>
    /// <returns>The payment id, or <see langword="null"/> when the body has no <c>id</c> field or its value is not shaped like a payment id.</returns>
    public static string? ParsePaymentId(ReadOnlySpan<byte> body)
    {
        var text = Encoding.UTF8.GetString(body);
        foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0 || Decode(pair[..separator]) != IdField)
            {
                continue;
            }

            var value = Decode(pair[(separator + 1)..]);
            return MolliePaymentIds.IsPaymentId(value) ? value : null;
        }

        return null;
    }

    /// <summary>Decodes one form component: a plus is a space and a percent sequence is a byte.</summary>
    /// <param name="component">The component as written in the form.</param>
    /// <returns>The decoded text.</returns>
    private static string Decode(string component)
    {
        return Uri.UnescapeDataString(component.Replace('+', ' '));
    }
}
