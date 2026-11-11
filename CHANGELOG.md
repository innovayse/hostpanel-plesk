# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows semantic versioning.

## [Unreleased]

## [1.0.0]

First release as a separate plugin package. The behaviour is that of the Plesk provider that shipped inside Hostpanel,
moved onto the SDK's panel contract.

### Added

- `IProvisioningPanelPlugin` on Hostpanel.Sdk 3.5.0: create, suspend, unsuspend, terminate, change package, change password, single sign-on and connection test. Usage and listing answer `NotSupported`.
- The plugin icon and the marketplace images use the official Plesk logo from plesk.com/brand, unaltered, with the clear space its guidelines ask for.
- Marketplace listing: a cover and two screenshots (the servers list and the server settings form) with their editable sources in `design/`, generic example data only.
- Every request goes through the host's `IPanelTransport`, so the host's address guard, timeouts and no retry rule apply.
- Outcomes instead of exceptions: a refusal Plesk gives is a `PanelOperationOutcome` with a `PanelRefusalReason`; the plugin throws only when it does not know what happened, for example when Plesk cannot be reached.
- A reply is read as a stream and refused once it passes 16 MiB, whether or not its length is announced.
- Values the XML API cannot carry (control characters, lone surrogates and non-characters in a user name, domain, password or package) are refused before anything is sent, a refused domain is reported as `DomainInvalid`, and the single sign-on address refuses the same ranges the host never dials (link-local, multicast, reserved, broadcast and cloud metadata addresses).

### Changed

- Delivered as a signed package instead of being part of the Hostpanel image.
- A lost answer to a create is no longer reported as a refusal; the operation throws and the host retries it.
- The manifest lists the `provisioningPanel` capability and serves the `plesk` server module.
