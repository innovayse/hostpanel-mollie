# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.3.0]

### Added

- More than one currency (innovayse/hostpanel-sdk#95, `PaymentInstruction.Currency` of SDK 3.19.0). The plugin now
  answers `AcceptsCurrency` for every currency Mollie settles in, creates each payment in the currency of its invoice,
  and charges a saved method in the currency of the charge. The `currency` setting is only the default that
  `CurrencyCode` reports and that a payment naming none (an older host) is created in; it is shown as "Default
  currency". A refund checks `RefundInstruction.Currency` against the currency of the payment and refuses a
  difference before anything is sent.
- Chargebacks. A paid payment Mollie says was charged back for all of its amount (`amountChargedBack`) is reported as
  `GatewayPaymentState.Reversed`, so the host reverses the payment and reopens the invoice. A part charged back leaves
  the payment paid, because the state has no partial form, and logs a warning. An amount charged back that cannot be
  read, or is in another currency, is pending and credits nothing. A stored charge that was charged back is declined.
- Refunds that finish later, through `IPaymentRefundStatePlugin`. `StartRefundAsync` answers completed for a `refunded`
  refund and pending for `queued`, `pending` and `processing`, so the host keeps the amount reserved, and
  `GetRefundStateAsync` reads `GET /v2/payments/{id}/refunds/{refundId}` until the refund is completed or failed
  (`failed`, `canceled`). A status the plugin does not know is raised, never reported as done.
- Tests that record every log line of create, status, refund (refusals and transport failures) and the webhook, and prove that no API key, Mollie error text, payer email, mandate or customer detail reaches a log.

### Changed

- The SDK pin moves from 3.11.0 to 3.19.0 and `minHostVersion` from 0.10.0 to 0.12.0, the first Hostpanel that ships
  it; the manifest names the package in `sdkPackageVersion`.
- `RefundAsync(RefundInstruction, ...)` now goes through `StartRefundAsync` and answers the same reference as before.

## [1.2.2]

### Fixed

- The minimum host version is 0.10.0, the first Hostpanel that ships Hostpanel.Sdk 3.11.0, so the marketplace accepts the package.

## [1.2.1]

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.2.0]

### Added

- A payment webhook. A payment created with the callback address the host gives (`PaymentInstruction.CallbackBaseUrl`)
  is told to notify `/webhook` under it (`webhookUrl`), and the plugin declares that route under `api.callbacks` with the
  `endpoints` capability. Mollie posts only the id of the payment and signs nothing, so the endpoint treats the body as a
  hint: when it holds a payment id it asks the host to read that payment again (`RequestOrderReadAsync`), which asks
  Mollie with the API key, and it answers an empty `200` whatever arrives. A forged id costs one extra read and settles
  nothing. A host that gives no callback address, or one that is not an absolute https address, gets payments without a
  webhook and settles by polling as before.
- Each saved method reports its kind: a card, the SEPA direct debit mandate, or the PayPal wallet.

### Changed

- The SDK pin moves from 3.7.0 to 3.11.0, and `minHostVersion` from 0.4.0 to 0.8.0 because the webhook uses members that
  came with 3.11.0.
- The conversion between minor units and Mollie's decimal text uses the SDK's `PluginMoney`, and the number of decimals of
  a currency comes from the SDK's ISO 4217 table. The plugin keeps only the list of currencies Mollie settles in and its
  refusal of a zero or negative amount. A decimal text with no digit before or after the dot is no longer read as an
  amount.

## [1.1.0]

### Added

- Saved methods through `IStoredCredentialPlugin` (the `storedCredentials` capability), on Mollie's own recurring model:
  a Mollie customer per client, kept in the plugin store, and a mandate per method. A session that only stores a method is
  a first payment with no amount; a payment the host asks to save the method of is the first payment of the customer and
  reports the stored method in `GatewayPaymentStatus.SavedMethod`. The methods are listed live from the mandates (card,
  SEPA and PayPal), the default is kept in the plugin store, a method is removed by revoking its mandate, and a charge is
  a recurring payment against the mandate that is found again by the host's idempotency key.
- Test Connection through `IPluginStatus`: the plugin reads the methods enabled for the profile of the key and reports
  healthy, degraded (no method enabled) or unavailable (key refused, a setting missing or wrong, Mollie not reachable).
- The payer's e-mail address is sent as `billingAddress.email`, which bank transfer payments need.
- Unit tests for the request bodies, the status mapper, the endpoints and the API exception, which were only covered
  indirectly, and a source rules test that keeps every line of the source and the tests within 120 columns.

### Changed

- A payment Mollie does not know is raised by the status read instead of being reported as declined, because a key of
  another profile or organisation reads the same way. A decline is only a state Mollie reports itself.
- An empty `currency` setting and an empty `mode` setting are refused like a wrong value. The silent fallbacks to euros and
  to test mode are removed.
- A refund is compared with the `amountRemaining` of the payment before it is sent, and a payment that does not say how much
  can still be refunded fails closed. A retry that finds its earlier refund is answered before the check.
- The source and the tests are rewrapped to 120 columns.
- `MollieApiException` moved to `Application/Exceptions` so the Application services can handle it without naming
  Infrastructure; `rules/plugin.md` says so. It also says that `sdkVersion` is the plugin contract level (`1.0`), not the
  version of the SDK package.
- The README records what is not built and why: webhooks, chargebacks, more than one currency, the expiry from the invoice,
  payment links, Mollie subscriptions and the Orders API.

## [1.0.2] - 2026-11-12

### Changed

- Calls to Mollie go through the SDK `PluginHttp` helper (`Hostpanel.Sdk` 3.7.0): the deadline, the wrapping of a refused or dropped connection, the check of the final host and a size limit of 1 MiB on the answer body replace the hand-written versions. A transport fault arrives as `PluginHttpException` with `PluginHttpFault.Transport` and is mapped to `MollieApiException` in one place, without the address or the cause.
- The `Hostpanel.Sdk` pin moves from 3.5.0 to 3.7.0.

### Added

- Tests for a broken connection, an oversized answer and `PluginHttpContract.AssertRedirectIsNotFollowedAsync`.

## [1.0.1] - 2026-11-12

### Fixed

- A Mollie status word is matched by exact name only: a word with a comma, a digit, a space or any other non-letter now reads as unknown, so a malformed list of statuses can no longer combine into a member that counts as paid.

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Mollie payment gateway plugin published by Innovayse, built against `Hostpanel.Sdk` 3.5.0, manifest version 2.
- Payments through the Mollie Payments API v2 on Mollie's hosted checkout, with an idempotency key per payment, the payer redirected only to a `mollie.com` address,
  and a status read that maps `paid`, the unfinished states and the declined states.
- Cancellation of an unsettled payment (`IPaymentCancelPlugin`), with the three outcomes the host understands.
- Full and partial refunds of a paid payment, safe to retry: the host's refund id is the idempotency key and is also kept in the refund's metadata and looked up
  on a retry.
- Typed settings: mode, test and live API keys (secrets, trimmed and checked against the mode) and currency, with English, Russian and Armenian texts and the
  Mollie origin in `externalOrigins`.
- No webhook: the SDK gives a callback no way to settle a payment, so settlement is the host's polling of the status.
- A status read reports `Paid` only when the answer is the payment that was asked for, in a known currency, with an amount that reads exactly; otherwise it is pending.
  Amounts are never rounded.
- A payment unknown under the key of the mode but known under the key of the other mode is raised as a mode mismatch. Refusals other than a missing payment are raised.
- A retry of a refund fails closed when the refund list has more pages than the first and the host id is not on it.
- The plugin icon, the cover and the screenshots show the official Mollie logo from the Mollie logo pack, unaltered.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their SVG sources in `design/`, shipped in the package. `PluginListingTests` pins the tags and the images.
- Unit tests over a fake HTTP handler, a layer architecture test, the house rules in `rules/`, `ci.yml` and a signed `release.yml`.
