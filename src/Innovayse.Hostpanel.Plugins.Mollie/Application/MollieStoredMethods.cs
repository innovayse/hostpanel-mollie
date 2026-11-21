using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.Mollie.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Mollie.Application;

/// <summary>
/// The stored methods of a customer, which at Mollie are mandates: finding the customer of a client, reading what a
/// finished save session or a first payment stored, listing, choosing the default and removing. The mandate id is the
/// method reference. A mandate is only ever read through the customer it belongs to, so a method reference of one
/// client can never act on another's. Mollie has no default method, so the choice is kept in the plugin store.
/// </summary>
internal sealed class MollieStoredMethods
{
    /// <summary>The HTTP status Mollie answers for a customer, mandate or payment it does not know.</summary>
    private const int NotFoundStatus = 404;

    /// <summary>The sequence type word of the first payment of a series, which creates the mandate.</summary>
    private const string FirstSequence = "first";

    /// <summary>The prefix of the store key under which the default method of a customer is kept.</summary>
    private const string DefaultKeyPrefix = "default:";

    /// <summary>The calls to Mollie.</summary>
    private readonly IMollieApi _api;

    /// <summary>The plugin-wide store the host provides.</summary>
    private readonly IPluginStore _store;

    /// <summary>
    /// Gets the answer for a session that stored nothing: abandoned, still open, failed, unknown or not a session of
    /// this plugin.
    /// </summary>
    public static SavedMethodResult NothingSaved { get; } = new(false, null);

    /// <summary>Initializes the stored methods.</summary>
    /// <param name="api">The calls to Mollie.</param>
    /// <param name="store">The plugin-wide store the host provides.</param>
    public MollieStoredMethods(IMollieApi api, IPluginStore store)
    {
        _api = api;
        _store = store;
    }

    /// <summary>
    /// Finds or creates the Mollie customer of a client. The customer id is kept in the plugin store under a name made
    /// from the client reference, so asking again answers the same customer.
    /// </summary>
    /// <param name="context">The host's client reference and contact details.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The customer reference, which is the Mollie customer id.</returns>
    /// <exception cref="ArgumentException">The client reference is blank.</exception>
    /// <exception cref="MollieApiException">Mollie refused the call, could not be reached, or named no
    /// customer.</exception>
    public async Task<CredentialCustomerResult> EnsureCustomerAsync(
        CredentialCustomerContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var key = MollieRequestIds.ForCustomer(context.ClientReference);
        var kept = await _store.GetAsync(key, ct);
        if (MollieIdentifiers.IsCustomerId(kept))
        {
            return new CredentialCustomerResult(kept);
        }

        var id = await _api.CreateCustomerAsync(context.ClientReference, context.Email, context.Name, key, ct);
        if (!MollieIdentifiers.IsCustomerId(id))
        {
            throw new MollieApiException("create customer", MollieApiException.TransportFailure, null);
        }

        await _store.SetAsync(key, id, ct);
        return new CredentialCustomerResult(id);
    }

    /// <summary>
    /// Reads what a save session stored. The session is the first payment of the customer that asked for the mandate,
    /// so the answer follows from Mollie's own state and asking again gives the same answer.
    /// </summary>
    /// <param name="sessionId">The payment id of the session.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The stored method when the payment is paid and its mandate can be charged, otherwise a result that says nothing
    /// was saved. A session Mollie does not know is nothing saved too.
    /// </returns>
    /// <exception cref="InvalidOperationException">An answer is for another payment.</exception>
    /// <exception cref="MollieApiException">Mollie refused a call for a reason other than a missing record.</exception>
    public async Task<SavedMethodResult> CompleteAsync(string sessionId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        MolliePayment payment;
        try
        {
            payment = await _api.GetPaymentAsync(sessionId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            return NothingSaved;
        }

        if (!payment.IsFor(sessionId))
        {
            throw new InvalidOperationException("Mollie: the answer is not for the session that was asked for.");
        }

        var method = await SavedMethodOfAsync(payment, ct);
        return method is null ? NothingSaved : new SavedMethodResult(true, method);
    }

    /// <summary>
    /// Reads the method a payment stored. A payment stores a method only when it is the first of a series, is paid, and
    /// names a customer and a mandate that can still be charged; anything else stores nothing, which is never a failure
    /// of the payment.
    /// </summary>
    /// <param name="payment">The payment as Mollie reports it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The stored method, or <see langword="null"/> when the payment stored none.</returns>
    /// <exception cref="InvalidOperationException">The answer for the mandate is for another mandate.</exception>
    /// <exception cref="MollieApiException">Mollie refused the read for a reason other than a missing
    /// mandate.</exception>
    public async Task<SavedMethod?> SavedMethodOfAsync(MolliePayment payment, CancellationToken ct)
    {
        var isPaidFirstPayment = string.Equals(payment.SequenceType, FirstSequence, StringComparison.Ordinal)
            && MollieWire.Parse(payment.Status, MolliePaymentStatus.Unknown) == MolliePaymentStatus.Paid;
        if (!isPaidFirstPayment
            || payment.CustomerId is not { } customerId
            || payment.MandateId is not { } mandateId
            || !MollieIdentifiers.IsCustomerId(customerId)
            || !MollieIdentifiers.IsMandateId(mandateId))
        {
            return null;
        }

        var mandate = await FindMandateAsync(customerId, mandateId, ct);
        return mandate is { IsUsable: true } ? ToMethod(mandateId, mandate, false) : null;
    }

    /// <summary>
    /// Lists the methods of a customer: the mandates that can be charged, newest first. The default is the mandate the
    /// host chose, or the newest one when none was chosen or the chosen one is gone.
    /// </summary>
    /// <param name="customerRef">The Mollie customer id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The methods; empty when the customer has none.</returns>
    /// <exception cref="ArgumentException">The customer reference is not a customer id.</exception>
    public async Task<IReadOnlyList<SavedMethod>> ListAsync(string customerRef, CancellationToken ct)
    {
        RequireCustomerId(customerRef);
        var usable = new List<(string Id, MollieMandate Mandate)>();
        foreach (var mandate in await _api.ListMandatesAsync(customerRef, ct))
        {
            if (mandate.Id is { } id && MollieIdentifiers.IsMandateId(id) && mandate.IsUsable)
            {
                usable.Add((id, mandate));
            }
        }

        if (usable.Count == 0)
        {
            return [];
        }

        var chosen = await _store.GetAsync(DefaultKeyPrefix + customerRef, ct);
        var defaultId = usable.Any(m => m.Id == chosen) ? chosen : usable[0].Id;
        return usable.Select(m => ToMethod(m.Id, m.Mandate, m.Id == defaultId)).ToList();
    }

    /// <summary>Makes a mandate the default method of its customer.</summary>
    /// <param name="customerRef">The Mollie customer id.</param>
    /// <param name="methodRef">The mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the default is recorded.</returns>
    /// <exception cref="InvalidOperationException">
    /// The mandate is not the customer's or cannot be charged, so it is never made the default.
    /// </exception>
    public async Task SetDefaultAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireCustomerId(customerRef);
        RequireMandateId(methodRef);
        var mandate = await FindMandateAsync(customerRef, methodRef, ct);
        if (mandate is not { IsUsable: true })
        {
            throw new InvalidOperationException(
                "Mollie: the mandate is not the customer's or cannot be charged, so it is not made the default.");
        }

        await _store.SetAsync(DefaultKeyPrefix + customerRef, methodRef, ct);
    }

    /// <summary>
    /// Revokes a mandate. A mandate Mollie does not know under the customer is already gone, so removing it again
    /// changes nothing. The record of the default is dropped when it pointed at the mandate.
    /// </summary>
    /// <param name="customerRef">The Mollie customer id.</param>
    /// <param name="methodRef">The mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the mandate is revoked.</returns>
    /// <exception cref="MollieApiException">Mollie refused to revoke the mandate or could not be reached.</exception>
    public async Task RemoveAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireCustomerId(customerRef);
        RequireMandateId(methodRef);
        try
        {
            await _api.RevokeMandateAsync(customerRef, methodRef, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            // Not there under this customer: nothing to remove.
        }

        var defaultKey = DefaultKeyPrefix + customerRef;
        if (string.Equals(await _store.GetAsync(defaultKey, ct), methodRef, StringComparison.Ordinal))
        {
            await _store.RemoveAsync(defaultKey, ct);
        }
    }

    /// <summary>
    /// Reads one mandate of a customer and checks it is the one asked for. Mollie answers a mandate under the customer
    /// it belongs to only, so a mandate of another customer is not found.
    /// </summary>
    /// <param name="customerId">The Mollie customer id.</param>
    /// <param name="mandateId">The Mollie mandate id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The mandate, or <see langword="null"/> when Mollie does not know it under the customer.</returns>
    /// <exception cref="InvalidOperationException">The answer is for another mandate.</exception>
    private async Task<MollieMandate?> FindMandateAsync(string customerId, string mandateId, CancellationToken ct)
    {
        MollieMandate mandate;
        try
        {
            mandate = await _api.GetMandateAsync(customerId, mandateId, ct);
        }
        catch (MollieApiException ex) when (ex.HttpStatus == NotFoundStatus)
        {
            return null;
        }

        return mandate.IsFor(mandateId)
            ? mandate
            : throw new InvalidOperationException("Mollie: the answer is not for the mandate that was asked for.");
    }

    /// <summary>Builds the stored method of a mandate.</summary>
    /// <param name="id">The mandate id.</param>
    /// <param name="mandate">The mandate.</param>
    /// <param name="isDefault">Whether this is the customer's default method.</param>
    /// <returns>The method.</returns>
    private static SavedMethod ToMethod(string id, MollieMandate mandate, bool isDefault)
    {
        return new SavedMethod(id, mandate.Brand, mandate.Last4, mandate.ExpiryMonth, mandate.ExpiryYear, isDefault)
        {
            Kind = mandate.Kind,
        };
    }

    /// <summary>Refuses a customer reference that is not a Mollie customer id.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <exception cref="ArgumentException">The reference is not a customer id.</exception>
    private static void RequireCustomerId(string customerRef)
    {
        if (!MollieIdentifiers.IsCustomerId(customerRef))
        {
            throw new ArgumentException("The customer reference is not a Mollie customer id.", nameof(customerRef));
        }
    }

    /// <summary>Refuses a method reference that is not a Mollie mandate id.</summary>
    /// <param name="methodRef">The method reference.</param>
    /// <exception cref="ArgumentException">The reference is not a mandate id.</exception>
    private static void RequireMandateId(string methodRef)
    {
        if (!MollieIdentifiers.IsMandateId(methodRef))
        {
            throw new ArgumentException("The method reference is not a Mollie mandate id.", nameof(methodRef));
        }
    }
}
