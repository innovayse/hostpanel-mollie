# Hostpanel Mollie plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an invoice on Mollie's own
checkout page, where Mollie offers the payment methods enabled on the account (cards, iDEAL and others); the plugin reports the payment's state to the host,
cancels an unsettled payment and refunds a paid one on request. It is an external plugin: a separate .NET class library that references only the published
`Hostpanel.Sdk` package.

- Plugin id: `mollie`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.5.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Mollie Payments API v2, `https://api.mollie.com`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Mollie API | Notes |
|---|---|---|
| Start a payment | `POST /v2/payments` | One payment with the amount, a description (the invoice text, else the order number), the return address as `redirectUrl`, the order number in `metadata`, and a `locale` when Mollie has one for the payer's language. The payer is redirected to the `checkout` link. Only a `mollie.com` address is ever returned to the host. The return address must be an absolute `https` address. The `Idempotency-Key` is a digest of the order number, amount, currency and return address, so a retry cannot create a second payment and a changed request never gets an earlier payment back. |
| Read the status | `GET /v2/payments/{id}` | `paid` is `Paid`, with the payment id as transaction id and the amount and currency, which the host compares with the invoice, but only when the answer checks out: it is the payment that was asked for, its currency is one the plugin knows, and its amount reads exactly (a value with more decimals than the currency has is never rounded). Anything else that says `paid` is `Pending` and logs a warning, so it credits nothing. `open`, `pending`, `authorized` and every unknown status are `Pending`. `expired`, `canceled` and `failed` are `Declined`. A payment id Mollie does not know is declined, unless the key of the other mode is saved and knows it: then the plugin raises a clear mode mismatch error, because the payment was made in the other mode. Every other refusal (401, 403, 422, 429) and an outage are raised, never read as a state, so the host asks again. |
| Cancel | `GET` payment, then `DELETE /v2/payments/{id}` | Implements `IPaymentCancelPlugin`. Cancels only a payment Mollie marks `isCancelable`. Answers `AlreadyCancelled` for a cancelled payment and `NotCancellable` for a payment that cannot be (also when Mollie refuses the delete with 422 because it settled meanwhile). A payment unknown under the key of the mode but known under the other key is raised as a mode mismatch. Anything else, including 401, 403 and 429, is raised. |
| Refund | `GET` payment, `GET /v2/payments/{id}/refunds`, then `POST /v2/payments/{id}/refunds` | Full or partial, in the payment's currency, only for a `paid` payment. The host's refund id is the `Idempotency-Key` and is also kept in the refund's `metadata`: a retry first looks the id up among the payment's refunds and answers the reference of the refund found, so it cannot refund twice even after Mollie has forgotten the idempotency key. When the refund list has more than one page and the host id is not on the first, the refund fails closed instead of risking a second one. A refund that is `failed`, `canceled` or has an unknown status is raised, never reported as done. `queued`, `pending`, `processing` and `refunded` are accepted. |

Amounts: the host's minor units are converted with the currency's ISO 4217 exponent. Mollie takes the value as text with that many decimals (`10.50`, and `1050` for
yen and krona). An amount Mollie reports with more decimals than the currency has is not rounded.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which API key is used. An empty value means test; any other value is refused, so a typo cannot reach live money. |
| `test_api_key` | secret | for test mode | The test API key from the Mollie dashboard, starting with `test_`. Stored encrypted by the host and never logged. |
| `live_api_key` | secret | for live mode | The live API key, starting with `live_`. A key that does not start with the prefix of the active mode is refused before any call. |
| `currency` | select (29 Mollie currencies) | yes | The one currency the plugin charges in. The host offers Mollie only for invoices in this currency. |

The key of the inactive mode may stay empty, but when it is saved the plugin uses it for one extra look, to tell a payment made in the other mode from one that does not exist. Mollie has one API host; the key decides whether a payment is a test payment. A key is trimmed before it is used.

## No webhook

The plugin has no webhook route. Mollie notifies a payment's `webhookUrl` with only the payment id, and the SDK gives a callback no way to settle a payment, so such an endpoint would only cost a call to Mollie for every anonymous request and change nothing. Payments settle through `GetStatusAsync`, which the host's reconciliation polls and which always reads Mollie's own state. Payments are created without a webhook address.

## Assumptions to verify in the sandbox

These follow Mollie's published API and have not been run against Mollie from this repository, because the tests never reach the network:

- A refund created with a `metadata` object returns that object in the refund list, which the retry lookup relies on.
- `DELETE /v2/payments/{id}` answers `200` with the payment, and `422` for a payment that is no longer cancelable.
- ISK and JPY take whole units and every other listed currency takes its ISO 4217 decimals.

## Marketplace listing

The cover and three screenshots are in `screenshots/` and ship in the package; their editable SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon, the cover and the screenshots show the official Mollie logo, unaltered: black on white in the icon (with the clear space of the official clear space file) and the official white version on the dark cover and hero. It comes from the Mollie logo pack on Mollie's resources page, https://www.mollie.com/resources. The Mollie name and logo belong to Mollie B.V. and are used here only to identify the service this plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
