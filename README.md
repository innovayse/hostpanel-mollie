# Hostpanel Mollie plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an invoice on Mollie's own
checkout page, where Mollie offers the payment methods enabled on the account (cards, iDEAL and others); the plugin reports the payment's state to the host
(including a payment charged back), cancels an unsettled payment and refunds a paid one on request, in the currency of
the invoice. It is an external plugin: a separate .NET class library that references only the published
`Hostpanel.Sdk` package.

- Plugin id: `mollie`, type `Payment`, manifest version 2, needs Hostpanel 0.12.0 or later.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Mollie Payments API v2, `https://api.mollie.com`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Mollie API | Notes |
|---|---|---|
| Start a payment | `POST /v2/payments` | One payment with the amount, a description (the invoice text, else the order number), the return address as `redirectUrl`, the order number in `metadata`, and a `locale` when Mollie has one for the payer's language. The payer is redirected to the `checkout` link. Only a `mollie.com` address is ever returned to the host. The return address must be an absolute `https` address. The `Idempotency-Key` is a digest of the order number, amount, currency, return address and customer, so a retry cannot create a second payment and a changed request never gets an earlier payment back. The payer's e-mail address, when it is a plain address, is sent as `billingAddress.email`, which bank transfer payments need to send their instructions. When the host gives its callback address, the payment is told to notify the webhook under it (`webhookUrl`, see "Webhook" below). A payment the host asks to save the method of (`SavePaymentMethod` with a Mollie customer in `CustomerRef`) is the first payment of that customer (`sequenceType` `first`, `customerId`), so Mollie creates the mandate. |
| Read the status | `GET /v2/payments/{id}` | `paid` is `Paid`, with the payment id as transaction id and the amount and currency, which the host compares with the invoice, but only when the answer checks out: it is the payment that was asked for, its currency is one the plugin knows, and its amount reads exactly (a value with more decimals than the currency has is never rounded). Anything else that says `paid` is `Pending` and logs a warning, so it credits nothing. `open`, `pending`, `authorized` and every unknown status are `Pending`. `expired`, `canceled` and `failed` are `Declined`. A payment id Mollie does not know is raised, never read as declined, because a key of another profile or organisation reads the same way; when the key of the other mode is saved and knows the payment, the error says it is a mode mismatch. A decline is only ever a state Mollie reports itself. Every other refusal (401, 403, 422, 429) and an outage are raised too, so the host asks again. A paid first payment that created a mandate also reports the stored method in `GatewayPaymentStatus.SavedMethod`. |
| Cancel | `GET` payment, then `DELETE /v2/payments/{id}` | Implements `IPaymentCancelPlugin`. Cancels only a payment Mollie marks `isCancelable`. Answers `AlreadyCancelled` for a cancelled payment and `NotCancellable` for a payment that cannot be (also when Mollie refuses the delete with 422 because it settled meanwhile). A payment unknown under the key of the mode but known under the other key is raised as a mode mismatch. Anything else, including 401, 403 and 429, is raised. |
| Refund | `GET` payment, `GET /v2/payments/{id}/refunds`, then `POST /v2/payments/{id}/refunds` | Full or partial, in the payment's currency, only for a `paid` payment. The host's refund id is the `Idempotency-Key` and is also kept in the refund's `metadata`: a retry first looks the id up among the payment's refunds and answers the reference of the refund found, so it cannot refund twice even after Mollie has forgotten the idempotency key. When the refund list has more than one page and the host id is not on the first, the refund fails closed instead of risking a second one. A refund for more than `amountRemaining` of the payment is refused before it is sent; a payment that does not say how much can still be refunded fails closed, and a retry that finds its earlier refund is answered before this check. A refund that is `failed`, `canceled` or has an unknown status is raised, never reported as done. `queued`, `pending`, `processing` and `refunded` are accepted. |
| Refund state | `GET /v2/payments/{id}/refunds/{refundId}` | Implements `IPaymentRefundStatePlugin`. Starting a refund answers completed for `refunded` and pending for `queued`, `pending` and `processing`; the host keeps the amount reserved and reads the refund again until it is `refunded` (completed) or `failed` and `canceled` (failed). A refund status the plugin does not know is raised. A refund whose `RefundInstruction.Currency` differs from the payment's currency is refused before it is sent. |
| Chargebacks | `amountChargedBack` of `GET /v2/payments/{id}` | A paid payment charged back for its whole amount is reported as `Reversed`, so the host reopens the invoice. A part charged back stays paid and logs a warning. An amount that cannot be read is pending. |
| Test Connection | `GET /v2/methods` | The plugin reports its state through `IPluginStatus`: healthy when Mollie accepts the key of the mode (the detail lists the enabled methods), degraded when no method is enabled, unavailable when the key is refused (401 or 403), a setting is missing or wrong, or Mollie cannot be asked. The detail never repeats a key or a vendor text. |
| Saved methods | customers and mandates | Implements `IStoredCredentialPlugin` (the `storedCredentials` capability). See "Saved methods" below. |

Currencies: every currency Mollie settles in is accepted (`AcceptsCurrency`), and each payment, charge and refund is in
the currency of its invoice (`PaymentInstruction.Currency`, `StoredChargeInstruction.Currency`, `RefundInstruction.Currency`).
The `currency` setting is the default, used for `CurrencyCode`, for the payment that only stores a method and for a host
that sends no currency.

Amounts: the host's minor units are converted with the SDK's `PluginMoney` and the currency's ISO 4217 decimals. Mollie takes the value as text with that many decimals (`10.50`, and `1050` for
yen and krona). An amount Mollie reports with more decimals than the currency has is not rounded.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which API key is used. An empty value or any value other than these is refused, so a typo or a half-configured plugin cannot reach live money. |
| `test_api_key` | secret | for test mode | The test API key from the Mollie dashboard, starting with `test_`. Stored encrypted by the host and never logged; tests capture every log line of create, status, refund and the webhook, including refusals and transport failures, and assert no API key, Mollie error text, payer email, mandate or customer detail appears. |
| `live_api_key` | secret | for live mode | The live API key, starting with `live_`. A key that does not start with the prefix of the active mode is refused before any call. |
| `currency` | select (29 Mollie currencies) | yes | The default currency. An empty value is refused like a wrong one. Invoices in any other Mollie currency are charged in their own currency. |

The key of the inactive mode may stay empty, but when it is saved the plugin uses it for one extra look, to tell a payment made in the other mode from one that does not exist. Mollie has one API host; the key decides whether a payment is a test payment. A key is trimmed before it is used.

## Saved methods

The plugin keeps payment methods the way Mollie does for recurring payments: a Mollie customer per client and a
mandate per method. The mandate id is the method reference the host keeps.

- **The customer.** `EnsureCustomerAsync` creates the customer (`POST /v2/customers`, the client reference in its
  `metadata`) under an idempotency key made from the client reference, and keeps the customer id in the plugin store under
  a name made from the same digest, so asking again answers the same customer without a call.
- **A session that only stores a method.** `BeginSaveMethodAsync` creates the first payment of the customer with an
  amount of `0.00` and sends the payer to Mollie's page (`SaveMethodMode.Redirect`); the payment id is the session id.
  `CompleteSaveMethodAsync` reads that payment: when it is paid and its mandate is valid, the method is stored, otherwise
  nothing was saved, and a session Mollie does not know is nothing saved too. A zero amount is what Mollie supports for a
  card; a bank account mandate (SEPA direct debit through iDEAL or Bancontact) comes from saving the method during a
  payment.
- **Saving during a payment.** A payment with `SavePaymentMethod` and a Mollie customer in `CustomerRef` is the first
  payment of the customer, and the status of that payment, once paid, carries the stored method in
  `GatewayPaymentStatus.SavedMethod`. A failure while reading the mandate is raised so the host asks again, and a mandate
  that cannot be charged leaves the payment paid with no method.
- **The list.** `ListMethodsAsync` lists the valid mandates of the customer, newest first: a card shows its brand, its
  last four digits and its expiry, a bank account shows `SEPA` and the last four characters of its IBAN, a PayPal account
  shows `PayPal`. Each method also reports its kind: `Card`, `Mandate` for the SEPA direct debit mandate and `Wallet` for PayPal. Mollie has no default method, so the choice made with `SetDefaultMethodAsync` is kept in the plugin
  store (`default:<customer id>`); without a choice, or when the chosen mandate is gone, the newest one is the default.
- **Removing.** `RemoveMethodAsync` revokes the mandate (`DELETE /v2/customers/{id}/mandates/{mandateId}`); a mandate
  already gone is not a failure.
- **Charging.** `ChargeAsync` reads the mandate under the customer (a mandate that is missing, not valid or not the
  customer's is `Declined`) and creates a recurring payment (`sequenceType` `recurring`, `customerId`, `mandateId`) in the
  plugin's currency only. The host's idempotency key is the base of the `Idempotency-Key` and is kept in the payment's
  `metadata`. `paid` is `Succeeded`, `open`, `pending` and `authorized` are `Pending`, `expired`, `canceled` and `failed`
  are `Declined`, and so is a payment Mollie refuses to create (422). Any other failure is raised, because the outcome is
  unknown.
- **Finding a charge.** `FindChargeAsync` reads the payments of the customer, newest first, up to ten pages of 250, and
  matches the key kept in the metadata. A customer with more payments than that is raised, never answered as not found.

Every id that reaches a path is checked to be a Mollie customer or mandate id first, so a reference cannot change a path.

## Decisions and what is not built

- **A part charged back is not reversed.** `GatewayPaymentState.Reversed` takes the whole payment back, so only a payment
  charged back for all of its amount is reported as reversed.
- **No failure reason is reported.** Mollie's reference documents no decline code on a payment (`details` is per method,
  and `statusReason` is for point of sale only), so `GatewayPaymentStatus.FailureReason` stays empty rather than mapped
  from a guess.
- **The expiry of a payment is not set from the invoice.** `expiresAt` is a read-only field of the payment, not a request
  parameter, so it cannot be set. `dueDate` is a `YYYY-MM-DD` date, and Mollie's reference does not say what a payment
  that names no method does with it; the payment is created without a method so the payer chooses on Mollie's page.
  Until that is confirmed in the test mode, `PaymentInstruction.DueAt` is not sent.
- **The payer's name, country and phone number are not sent.** Mollie's address object takes a name only together with a
  street, a city and a country, and the plugin has no street. A partial address could make a payment fail, so only the
  e-mail address is sent. Mollie documents no phone number for a hosted checkout payment.
- **Invoice lines are not sent.** Mollie's lines need a VAT rate and a VAT amount for each line, and the payment
  instruction carries no tax, so the lines would be invented numbers.
- **Payment links, Mollie subscriptions and the Orders API are not planned.** The host owns billing and its own renewal
  invoices, so a subscription at Mollie would only disagree with it, and Mollie steers new work to the Payments API, so a
  new integration does not use the Orders API. Payment links would only be needed if the host offered a "send link"
  action, which it does not.

## Webhook

A payment created with the callback address the host gives (`PaymentInstruction.CallbackBaseUrl`, an absolute https
address) carries `webhookUrl`, the base address with `/webhook` appended, and the plugin declares that route under
`api.callbacks` with the `endpoints` capability. Mollie posts `id=tr_xxxxx` as a url encoded form on every status change of
the payment and sends nothing else, and it signs nothing. The endpoint therefore decides nothing from the body: when the
body holds a payment id it asks the host to read that payment again (`RequestOrderReadAsync`), which calls
`GetStatusAsync` and so asks Mollie with the API key, and it answers an empty `200` whatever arrives, as Mollie asks, so a
body that is not a payment id never makes Mollie retry. A forged id costs one extra read and settles nothing. A host that
gives no callback address gets payments without a webhook, and every payment still settles through the host's polling of
`GetStatusAsync`.

## Assumptions to verify in the sandbox

These follow Mollie's published API and have not been run against Mollie from this repository, because the tests never reach the network:

- A refund created with a `metadata` object returns that object in the refund list, which the retry lookup relies on.
- `DELETE /v2/payments/{id}` answers `200` with the payment, and `422` for a payment that is no longer cancelable.
- ISK and JPY take whole units and every other listed currency takes its ISO 4217 decimals.
- A payment charged back carries `amountChargedBack` with the total charged back in the currency of the payment, and
  Mollie keeps its status `paid`; the webhook is called again for it, which asks the host to read it. If the webhook is
  not called, the host's polling of the status finds it.
- `GET /v2/payments/{id}/refunds/{refundId}` answers the refund with the status words `queued`, `pending`,
  `processing`, `refunded`, `failed` and `canceled`.
- A paid payment carries `amountRemaining` (the part that can still be refunded), which the refund check relies on.
- A first payment with an amount of `0.00` and `sequenceType` `first` is accepted for a card and creates a valid mandate,
  and a first payment with `customerId` creates the mandate named in the `mandateId` of the paid payment.
- `GET /v2/customers/{id}/mandates` lists the mandates newest first with `details.cardLabel`, `details.cardNumber` (the
  last four digits), `details.cardExpiryDate` for a card and `details.consumerAccount` for a bank account.
- A recurring payment keeps the `metadata` it was created with, and `GET /v2/customers/{id}/payments` returns it, newest
  first, with a next page link that carries the `from` cursor.
- `GET /v2/methods` with an API key lists the methods enabled for the profile of the key, and answers 401 for a key that
  is refused.
- A payment created with a `webhookUrl` is notified with the form post described under "Webhook", and Mollie accepts the
  base address the host gives with `/webhook` appended.
- Mollie remembers an `Idempotency-Key` for at least an hour, which is what keeps two creates of one customer apart from
  two customers.

These have not been run against Mollie either: running them needs a Mollie account in test mode, which the last change did
not have, so each stays listed until someone runs it. An assumption that fails is fixed in the code and covered by a test.

## Marketplace listing

The cover and three screenshots are in `screenshots/` and ship in the package; their editable SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon is Mollie's official square app icon, as the site of Mollie publishes it. The cover and the screenshots show the official Mollie logo, unaltered: the official white version on the dark cover and hero. The logo comes from the Mollie logo pack on Mollie's resources page, https://www.mollie.com/resources. The Mollie name and logo belong to Mollie B.V. and are used here only to identify the service this plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
