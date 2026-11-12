using System.Net;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>One canned answer of the fake Mollie.</summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The JSON body to answer.</param>
/// <param name="Fault">The exception to throw instead of answering, or <see langword="null"/> to answer.</param>
internal sealed record FakeReply(HttpStatusCode Status, string Body, Exception? Fault = null);
