using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Host;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// Answers Mollie's payment webhook. Mollie posts only the id of the payment that changed and signs nothing, so the
/// body is a hint and decides nothing: the endpoint asks the host to read that payment again through the plugin's own
/// status read, which asks Mollie with the API key. A forged id therefore costs one extra read and credits nothing.
/// </summary>
internal sealed class MollieWebhookEndpoint : IPluginEndpoints
{
    /// <summary>The media type of the empty answer.</summary>
    private const string TextContentType = "text/plain; charset=utf-8";

    /// <summary>The HTTP status Mollie wants: anything else makes it retry for about a day.</summary>
    private const int OkStatus = 200;

    /// <summary>Handles one webhook call.</summary>
    /// <param name="call">The matched callback call; its body is the url encoded form Mollie posted.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// An empty <c>200</c> whatever the body held, so an id that is not a payment id, or a host that cannot take a read
    /// request, never makes Mollie retry.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is <see langword="null"/>.</exception>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (MollieWebhook.ReadPaymentId(call.Body.Span) is { } paymentId && call.Host is IPluginHostPaymentApi host)
        {
            await host.RequestOrderReadAsync(paymentId, ct);
        }

        return PluginReply.Raw(OkStatus, ReadOnlyMemory<byte>.Empty, TextContentType);
    }
}
