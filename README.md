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
| Start a payment | `POST /v2/payments` | One payment with the amount, a description (the invoice text, else the order number), the return address as `redirectUrl`, the order number in `metadata`, a `locale` when Mollie has one for the payer's language, and the `webhookUrl` setting when it is set. The payer is redirected to the `checkout` link. Only a `mollie.com` address is ever returned to the host. The return address must be an absolute `https` address. The `Idempotency-Key` is a digest of the order number, amount, currency, return address and webhook address, so a retry cannot create a second payment and a changed request never gets an earlier payment back. |
| Read the status | `GET /v2/payments/{id}` | `paid` is `Paid`, with the payment id as transaction id and the amount and currency, which the host compares with the invoice. `open`, `pending`, `authorized` and every unknown status are `Pending`. `expired`, `canceled` and `failed` are `Declined`. A payment id Mollie does not know is declined; an outage is raised so the host asks again. |
| Cancel | `GET` payment, then `DELETE /v2/payments/{id}` | Implements `IPaymentCancelPlugin`. Cancels only a payment Mollie marks `isCancelable`. Answers `AlreadyCancelled` for a cancelled payment and `NotCancellable` for a payment that cannot be (also when Mollie refuses the delete with 422 because it settled meanwhile). Anything else is raised. |
| Refund | `GET` payment, `GET /v2/payments/{id}/refunds`, then `POST /v2/payments/{id}/refunds` | Full or partial, in the payment's currency, only for a `paid` payment. The host's refund id is the `Idempotency-Key` and is also kept in the refund's `metadata`: a retry first looks the id up among the payment's refunds and answers the reference of the refund found, so it cannot refund twice even after Mollie has forgotten the idempotency key. A refund that is `failed`, `canceled` or has an unknown status is raised, never reported as done. `queued`, `pending`, `processing` and `refunded` are accepted. |
| Receive a webhook | `GET /v2/payments/{id}` | Delivered by the host to the plugin's callback route; see "Webhooks" below. |

Amounts: the host's minor units are converted with the currency's ISO 4217 exponent. Mollie takes the value as text with that many decimals (`10.50`, and `1050` for
yen and krona).

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which API key is used. An empty value means test; any other value is refused, so a typo cannot reach live money. |
| `test_api_key` | secret | for test mode | The test API key from the Mollie dashboard, starting with `test_`. Stored encrypted by the host and never logged. |
| `live_api_key` | secret | for live mode | The live API key, starting with `live_`. A key that does not start with the prefix of the active mode is refused before any call. |
| `currency` | select (29 Mollie currencies) | yes | The one currency the plugin charges in. The host offers Mollie only for invoices in this currency. |
| `webhook_url` | text | no | The public `https` address of the callback route below. When empty, payments are created without a webhook address and their state is read by the host's status checks only. |

The key of the inactive mode may stay empty. Mollie has one API host; the key decides whether a payment is a test payment.

## Webhooks

The plugin declares one callback route in `plugin.json` (`api.callbacks`, with the `endpoints` capability) and receives it through `IPluginEndpoints`. Mollie
notifies the `webhookUrl` given when the payment was created, so set the `webhook_url` setting to this address, replacing the host name with your panel's:

```text
https://<your panel>/api/plugins/mollie/callback/webhook
```

(`/api/plugins/{id}/callback/<path>`, with the plugin id `mollie` and the path `/webhook`.) The address must be reachable from the internet; Mollie refuses
a local address.

What the plugin does with a delivery:

- Mollie posts only a form with the payment id (`id=tr_...`) and no signature, so nothing in the request is trusted. The id is checked for its shape, then the
  plugin fetches the payment from Mollie with the configured key. A body without a usable id is answered `400`, and so is a payment Mollie does not know under the
  key; a payment Mollie confirms is answered `200`, all as plain text.
- When Mollie cannot be asked (an outage, a missing or wrong key) the delivery is neither confirmed nor rejected, so the answer is `500` and Mollie sends it again.
- The SDK gives a callback no way to settle a payment, so the webhook never decides a payment's state. Payments settle through `GetStatusAsync`, which the host's
  reconciliation polls and which always reads Mollie's own state.

## Assumptions to verify in the sandbox

These follow Mollie's published API and have not been run against Mollie from this repository, because the tests never reach the network:

- A refund created with a `metadata` object returns that object in the refund list, which the retry lookup relies on.
- `DELETE /v2/payments/{id}` answers `200` with the payment, and `422` for a payment that is no longer cancelable.
- ISK and JPY take whole units and every other listed currency takes its ISO 4217 decimals.

## Marketplace listing

The cover and three screenshots are in `screenshots/` and ship in the package; their editable SVG sources are in `design/`. Only generic example data is shown.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
