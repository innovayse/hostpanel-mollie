using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Application.Exceptions;

/// <summary>The failure of a call to Mollie: what it carries and what its message may say.</summary>
public sealed class MollieApiExceptionTests
{
    /// <summary>The message names the operation, the HTTP status and the title, and nothing else.</summary>
    [Fact]
    public void Message_NamesTheOperationTheStatusAndTheTitle()
    {
        var ex = new MollieApiException("create payment", 422, "Unprocessable Entity");

        Assert.Equal("Mollie create payment failed: HTTP 422 Unprocessable Entity.", ex.Message);
        Assert.Equal(422, ex.HttpStatus);
        Assert.Equal("Unprocessable Entity", ex.Title);
    }

    /// <summary>A failure with no status says that there was no usable response.</summary>
    [Fact]
    public void Message_WithoutAStatus_SaysThereWasNoUsableResponse()
    {
        var ex = new MollieApiException("get payment", MollieApiException.TransportFailure, null);

        Assert.Equal("Mollie get payment failed: no usable response.", ex.Message);
        Assert.Equal(MollieApiException.TransportFailure, ex.HttpStatus);
        Assert.Null(ex.Title);
    }

    /// <summary>An empty title is left out like a missing one.</summary>
    [Fact]
    public void Message_WithAnEmptyTitle_LeavesTheTitleOut()
    {
        var ex = new MollieApiException("list refunds", 500, string.Empty);

        Assert.Equal("Mollie list refunds failed: HTTP 500.", ex.Message);
    }

    /// <summary>The exception that caused the failure is kept when there is one and absent otherwise.</summary>
    [Fact]
    public void InnerException_IsKeptWhenGiven()
    {
        var cause = new InvalidOperationException("cause");

        var withCause = new MollieApiException("create refund", 0, null, cause);
        var without = new MollieApiException("create refund", 0, null);

        Assert.Same(cause, withCause.InnerException);
        Assert.Null(without.InnerException);
    }
}
