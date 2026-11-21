using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Domain;

/// <summary>
/// A mandate of a customer as the plugin understands it, free of any wire format: the right to charge a stored card, a
/// bank account or a PayPal account without the payer present.
/// </summary>
/// <param name="Id">The mandate id, which is the method reference the host keeps.</param>
/// <param name="Status">The mandate status word exactly as Mollie wrote it, for example <c>valid</c>.</param>
/// <param name="Method">The method word of the mandate: <c>creditcard</c>, <c>directdebit</c> or <c>paypal</c>.</param>
/// <param name="CardLabel">The card brand, for a card mandate; <see langword="null"/> otherwise.</param>
/// <param name="CardNumber">The last four digits of the card, for a card mandate; <see langword="null"/>
/// otherwise.</param>
/// <param name="CardExpiryDate">The expiry date of the card as <c>yyyy-MM-dd</c>, or <see langword="null"/>.</param>
/// <param name="ConsumerAccount">The IBAN or the PayPal account of the payer, or <see langword="null"/>.</param>
internal sealed record MollieMandate(
    string? Id,
    string? Status,
    string? Method,
    string? CardLabel,
    string? CardNumber,
    string? CardExpiryDate,
    string? ConsumerAccount)
{
    /// <summary>The number of characters a stored method shows of its card number or account.</summary>
    private const int ShownDigits = 4;

    /// <summary>The format of the expiry date of a card.</summary>
    private const string ExpiryFormat = "yyyy-MM-dd";

    /// <summary>The method word of a card mandate.</summary>
    private const string CardMethod = "creditcard";

    /// <summary>The method word of a bank account mandate.</summary>
    private const string BankMethod = "directdebit";

    /// <summary>The method word of a PayPal mandate.</summary>
    private const string PayPalMethod = "paypal";

    /// <summary>The name shown for a bank account mandate.</summary>
    private const string BankBrand = "SEPA";

    /// <summary>The name shown for a PayPal mandate.</summary>
    private const string PayPalBrand = "PayPal";

    /// <summary>Gets a value indicating whether the mandate can be charged: only a valid one can.</summary>
    public bool IsUsable => MollieWire.Parse(Status, MollieMandateStatus.Unknown) == MollieMandateStatus.Valid;

    /// <summary>Gets the name shown for the method: the card brand, <c>SEPA</c> or <c>PayPal</c>.</summary>
    public string? Brand => Method switch
    {
        CardMethod => CardLabel,
        BankMethod => BankBrand,
        PayPalMethod => PayPalBrand,
        _ => null,
    };

    /// <summary>
    /// Gets the kind of stored method the mandate is: a card, the SEPA direct debit mandate the payer signed, or a
    /// PayPal wallet. A method word Mollie adds later reads as a card, the SDK's default, and shows no brand.
    /// </summary>
    public SavedMethodKind Kind => Method switch
    {
        BankMethod => SavedMethodKind.Mandate,
        PayPalMethod => SavedMethodKind.Wallet,
        _ => SavedMethodKind.Card,
    };

    /// <summary>
    /// Gets the last characters shown for the method: the last four digits of a card, or of the IBAN of a bank account.
    /// A PayPal account shows none, because it is an e-mail address.
    /// </summary>
    public string? Last4 => Method switch
    {
        CardMethod => CardNumber,
        BankMethod => LastCharacters(ConsumerAccount),
        _ => null,
    };

    /// <summary>Gets the expiry month of a card, or zero for a method that does not expire.</summary>
    public int ExpiryMonth => ExpiryOfCard()?.Month ?? 0;

    /// <summary>Gets the four digit expiry year of a card, or zero for a method that does not expire.</summary>
    public int ExpiryYear => ExpiryOfCard()?.Year ?? 0;

    /// <summary>
    /// Tells whether this answer is for the mandate that was asked about. Every use of an answer checks it first, so an
    /// answer for another mandate is never charged or removed in the name of the one asked for.
    /// </summary>
    /// <param name="requestedId">The mandate id that was asked about.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }

    /// <summary>Reads the expiry date of a card mandate.</summary>
    /// <returns>The date, or <see langword="null"/> when the mandate has none or it cannot be read.</returns>
    private DateOnly? ExpiryOfCard()
    {
        return Method == CardMethod
            && DateOnly.TryParseExact(
                CardExpiryDate, ExpiryFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    /// <summary>Takes the last characters of a text.</summary>
    /// <param name="text">The text; may be <see langword="null"/>.</param>
    /// <returns>The last four characters, or <see langword="null"/> when the text is shorter or empty.</returns>
    private static string? LastCharacters(string? text)
    {
        return text is { Length: >= ShownDigits } ? text[^ShownDigits..] : null;
    }
}
