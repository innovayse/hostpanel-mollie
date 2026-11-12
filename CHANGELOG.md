# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
