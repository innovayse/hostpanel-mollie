# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Mollie payment gateway plugin published by Innovayse, built against `Hostpanel.Sdk` 3.5.0, manifest version 2.
- Payments through the Mollie Payments API v2 on Mollie's hosted checkout, with an idempotency key per payment, the payer redirected only to a `mollie.com` address,
  and a status read that maps `paid`, the unfinished states and the declined states.
- Cancellation of an unsettled payment (`IPaymentCancelPlugin`), with the three outcomes the host understands.
- Full and partial refunds of a paid payment, safe to retry: the host's refund id is the idempotency key and is also kept in the refund's metadata and looked up
  on a retry.
- Typed settings: mode, test and live API keys (secrets, checked against the mode), currency and webhook address, with English, Russian and Armenian texts and the
  Mollie origin in `externalOrigins`.
- A webhook route for the payment notification Mollie posts (only the payment id): the payment is fetched from Mollie to verify it, and the answer is plain text
  `200`, `400` or `500`.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their SVG sources in `design/`, shipped in the package. `PluginListingTests` pins the tags and the images.
- Unit tests over a fake HTTP handler, a layer architecture test, the house rules in `rules/`, `ci.yml` and a signed `release.yml`.
