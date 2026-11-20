using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Dtos;

/// <summary>
/// The error body of a failed call. Mollie also writes a free-text <c>detail</c>; it is deliberately not read, because
/// it can repeat what was sent.
/// </summary>
/// <param name="Title">The error title, the name of the HTTP status, for example <c>Unprocessable Entity</c>.</param>
internal sealed record MollieErrorWire([property: JsonPropertyName("title")] string? Title);
