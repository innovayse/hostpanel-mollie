namespace Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Exceptions;

/// <summary>
/// A call to Mollie failed: Mollie refused it, answered with something unreadable, or did not answer. The message names
/// the operation, the HTTP status and Mollie's error title, and nothing else: no response detail, no credential and no
/// payer data.
/// </summary>
public sealed class MollieApiException : Exception
{
    /// <summary>The <see cref="HttpStatus"/> of a failure that produced no HTTP status (a timeout or a broken connection).</summary>
    public const int TransportFailure = 0;

    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done, for example <c>create payment</c>.</param>
    /// <param name="httpStatus">The HTTP status, or <see cref="TransportFailure"/>.</param>
    /// <param name="title">Mollie's error title, for example <c>Unprocessable Entity</c>, or <see langword="null"/> when it gave none.</param>
    /// <param name="innerException">The exception that caused the failure, if any.</param>
    public MollieApiException(string operation, int httpStatus, string? title, Exception? innerException = null)
        : base(BuildMessage(operation, httpStatus, title), innerException)
    {
        Operation = operation;
        HttpStatus = httpStatus;
        Title = title;
    }

    /// <summary>Gets what was being done when the call failed.</summary>
    public string Operation { get; }

    /// <summary>Gets the HTTP status, or <see cref="TransportFailure"/> when there was none.</summary>
    public int HttpStatus { get; }

    /// <summary>Gets Mollie's error title (the name of the HTTP status), or <see langword="null"/>.</summary>
    public string? Title { get; }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status, or <see cref="TransportFailure"/>.</param>
    /// <param name="title">Mollie's error title, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(string operation, int httpStatus, string? title)
    {
        var status = httpStatus == TransportFailure ? "no usable response" : $"HTTP {httpStatus}";
        var name = string.IsNullOrEmpty(title) ? string.Empty : $" {title}";
        return $"Mollie {operation} failed: {status}{name}.";
    }
}
