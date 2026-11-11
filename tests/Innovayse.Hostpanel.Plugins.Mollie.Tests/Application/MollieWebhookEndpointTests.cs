using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application;

/// <summary>
/// The webhook as the host delivers it: a callback call with the raw form body. Mollie posts only the payment id, so the
/// plugin fetches the payment and answers by what Mollie says; a body without a usable id or a payment Mollie does not know
/// is refused, and an outage is answered with an error so Mollie sends the delivery again.
/// </summary>
public class MollieWebhookEndpointTests
{
    /// <summary>The form body Mollie posts for the sample payment.</summary>
    private const string Body = "id=" + MollieSamples.PaymentId;

    /// <summary>The plugin store the call carries.</summary>
    private readonly FakePluginStore _store = new();

    /// <summary>Builds the callback call the host would forward.</summary>
    /// <param name="body">The raw body.</param>
    /// <param name="area">The area the call is made through.</param>
    /// <param name="route">The declared route that matched.</param>
    /// <param name="method">The HTTP method of the call.</param>
    /// <returns>The call.</returns>
    private PluginCall CallWith(
        string body, PluginArea area = PluginArea.Callback, string route = "/webhook", PluginRouteMethod method = PluginRouteMethod.Post)
    {
        return new PluginCall
        {
            Area = area,
            Method = method,
            Route = route,
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = new FakePluginHost(),
            Store = _store,
            Headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Content-Type"] = ["application/x-www-form-urlencoded"],
            },
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/x-www-form-urlencoded",
        };
    }

    /// <summary>Reads the text of a raw reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>A payment Mollie confirms is acknowledged with a plain 200, and the plugin store is not touched.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesAPaymentMollieConfirms()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("paid"));

        var reply = await harness.Gateway.HandleAsync(CallWith(Body), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(200, reply.Status);
        Assert.StartsWith("text/plain", reply.ContentType, StringComparison.Ordinal);
        Assert.Equal("OK", TextOf(reply));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>The state is learned from Mollie with the configured key, never from the request: the only call is a read of the payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AsksMollieForThePaymentWithTheConfiguredKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.OK, MollieSamples.Payment("open"));

        await harness.Gateway.HandleAsync(CallWith(Body), CancellationToken.None);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(MollieSamples.PaymentPath, request.Path);
        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, request.Headers["Authorization"]);
    }

    /// <summary>A body without a usable payment id is refused with 400 and Mollie is not asked anything.</summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("name=tr_7UhSN1zuXS")]
    [InlineData("id=../v2/profiles")]
    [InlineData("id=re_4qqhO89gsT")]
    public async Task HandleAsync_RefusesABodyWithoutAUsablePaymentId(string body)
    {
        var harness = new GatewayHarness();

        var reply = await harness.Gateway.HandleAsync(CallWith(body), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal("Invalid payment id", TextOf(reply));
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A payment Mollie does not know under the configured key is refused with 400.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesAPaymentMollieDoesNotKnow()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.NotFound, MollieSamples.Error(404, "Not Found"));

        var reply = await harness.Gateway.HandleAsync(CallWith(Body), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal("Unknown payment", TextOf(reply));
    }

    /// <summary>When Mollie cannot be asked the delivery is neither confirmed nor rejected: 500, so Mollie sends it again, and nothing leaks.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnswersAnErrorWhenMollieCannotBeAsked()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MollieSamples.PaymentPath, HttpStatusCode.ServiceUnavailable, MollieSamples.Error(503, "Service Unavailable"));

        var reply = await harness.Gateway.HandleAsync(CallWith(Body), CancellationToken.None);

        Assert.Equal(500, reply.Status);
        Assert.Equal("Verification is unavailable", TextOf(reply));
        Assert.DoesNotContain(MollieSamples.Detail, TextOf(reply), StringComparison.Ordinal);
    }

    /// <summary>A plugin without the key of its mode cannot verify anything and answers 500 rather than acknowledging.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnswersAnErrorWhenTheKeyIsNotConfigured()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MollieConfigKeys.TestApiKey] = null });

        var reply = await harness.Gateway.HandleAsync(CallWith(Body), CancellationToken.None);

        Assert.Equal(500, reply.Status);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A call that is not the declared callback route is a 404 problem, and Mollie is not asked anything.</summary>
    /// <param name="areaName">The area, by name.</param>
    /// <param name="route">The route.</param>
    /// <param name="methodName">The method, by name.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(nameof(PluginArea.Client), "/webhook", nameof(PluginRouteMethod.Post))]
    [InlineData(nameof(PluginArea.Callback), "/other", nameof(PluginRouteMethod.Post))]
    [InlineData(nameof(PluginArea.Callback), "/webhook", nameof(PluginRouteMethod.Get))]
    public async Task HandleAsync_RefusesACallThatIsNotTheDeclaredRoute(string areaName, string route, string methodName)
    {
        var harness = new GatewayHarness();
        var call = CallWith(Body, Enum.Parse<PluginArea>(areaName), route, Enum.Parse<PluginRouteMethod>(methodName));

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, reply.Kind);
        Assert.Equal(404, reply.Status);
        Assert.Empty(harness.Handler.Requests);
    }
}
