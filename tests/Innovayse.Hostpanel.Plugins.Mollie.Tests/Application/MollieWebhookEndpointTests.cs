using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// Mollie's payment webhook: a payment id only ever makes the plugin ask the host to read that payment again, and the
/// answer is an empty <c>200</c> whatever arrives.
/// </summary>
public sealed class MollieWebhookEndpointTests
{
    /// <summary>Builds the webhook call Mollie's post becomes.</summary>
    /// <param name="form">The posted form.</param>
    /// <param name="host">The host API bound to the call.</param>
    /// <returns>The call.</returns>
    private static PluginCall Call(string form, IPluginHostApi host)
    {
        return new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/webhook",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = new FakePluginStore(),
            Body = Encoding.UTF8.GetBytes(form),
            ContentType = "application/x-www-form-urlencoded",
        };
    }

    /// <summary>Checks the answer is the empty <c>200</c> Mollie wants.</summary>
    /// <param name="reply">The reply.</param>
    private static void AssertEmptyOk(PluginReply reply)
    {
        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(200, reply.Status);
        Assert.True(reply.RawBody.IsEmpty);
    }

    /// <summary>A payment id makes the plugin ask the host to read that payment, and nothing else happens.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_PaymentId_RequestsOneRead()
    {
        var host = new RecordingPaymentHostApi();

        var reply = await new MollieWebhookEndpoint().HandleAsync(
            Call("id=tr_7UhSN1zuXS", host), CancellationToken.None);

        AssertEmptyOk(reply);
        Assert.Equal(new[] { "tr_7UhSN1zuXS" }, host.Requested.ToArray());
    }

    /// <summary>A body that holds no payment id requests nothing and is still answered with a <c>200</c>.</summary>
    /// <param name="form">The posted form.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("id=")]
    [InlineData("id=ord_123")]
    [InlineData("id=tr_ab%2Fcd")]
    [InlineData("payment=tr_7UhSN1zuXS")]
    public async Task HandleAsync_BodyWithoutAPaymentId_RequestsNothing(string form)
    {
        var host = new RecordingPaymentHostApi();

        var reply = await new MollieWebhookEndpoint().HandleAsync(Call(form, host), CancellationToken.None);

        AssertEmptyOk(reply);
        Assert.Empty(host.Requested);
    }

    /// <summary>A host without the payment capability cannot take a read request, so the call is answered.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_HostWithoutThePaymentCapability_IsAnsweredWithoutARead()
    {
        var reply = await new MollieWebhookEndpoint().HandleAsync(
            Call("id=tr_7UhSN1zuXS", new PlainHostApi()), CancellationToken.None);

        AssertEmptyOk(reply);
    }

    /// <summary>The gateway the host loads answers the webhook through the same endpoint.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Gateway_HandleAsync_DelegatesToTheEndpoint()
    {
        var host = new RecordingPaymentHostApi();
        var harness = new GatewayHarness();

        var reply = await harness.Gateway.HandleAsync(Call("id=tr_7UhSN1zuXS", host), CancellationToken.None);

        AssertEmptyOk(reply);
        Assert.Equal(new[] { "tr_7UhSN1zuXS" }, host.Requested.ToArray());
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A missing call is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NullCall_IsRefused()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => new MollieWebhookEndpoint().HandleAsync(null!, CancellationToken.None));
    }
}
