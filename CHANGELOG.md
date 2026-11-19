# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows semantic versioning.

## [Unreleased]

### Added

- Tests and a README section pin that servers and services saved by Hostpanel's built-in provider keep working: the key
  is read from the access hash only, a server with no saved port is reached on 8443, and the provisioning reference is
  the bare login the built-in provider stored.

## [1.0.1] - 2026-11-12

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.7.0, because it calls the new
  `IPanelTransport.CreateClient(PanelServerConnection)`.
- The client of a call is created for its server, so the operator's setting "accept a self signed certificate" now
  works for Plesk servers, which install with a self signed certificate.
- The client uses `PluginHttp` of the SDK for the send, the bounded and timed read of the body and the check of the
  final host. The hand written body reader, connection fault wrapping and body deadline are gone. The wait for the
  headers now has its own deadline of a minute, and an answer that does not come from the server's own scheme, host and
  port is not read.
- The key and the password of a new subscription print as `SecretMask.Text` of the SDK.
- Tests run the SDK checks `PluginHttpContract.AssertRedirectIsNotFollowedAsync` and the two `PanelTransportContract`
  self signed checks against a transport double, and cover that a call asks for the client of its server.

## [1.0.0]

First release as a separate plugin package. The behaviour is that of the Plesk provider that shipped inside Hostpanel,
moved onto the SDK's panel contract.

### Added

- `IProvisioningPanelPlugin` on Hostpanel.Sdk 3.5.0: create, suspend, unsuspend, terminate, change package, change password, single sign-on and connection test. Usage and listing answer `NotSupported`.
- The plugin icon and the marketplace images use the official Plesk logo from plesk.com/brand, unaltered, with the clear space its guidelines ask for.
- Marketplace listing: a cover and two screenshots (the servers list and the server settings form) with their editable sources in `design/`, generic example data only.
- Every request goes through the host's `IPanelTransport`, so the host's address guard, connection and header timeouts and no retry rule apply. The plugin adds its own deadline for the reply body, because it reads the headers first and the host's client timeout then no longer covers the body.
- Outcomes instead of exceptions: a refusal Plesk gives is a `PanelOperationOutcome` with a `PanelRefusalReason`; the plugin throws only when it does not know what happened, for example when Plesk cannot be reached.
- A reply is read as a stream and refused once it passes 1 MiB, whether or not its length is announced, and a body that does not arrive within a minute of its headers is cut off and reported as a server that did not answer. A caller's cancellation stays a cancellation.
- Values the XML API cannot carry (control characters, lone surrogates and non-characters in a user name, domain, password or package) are refused before anything is sent, a refused domain is reported as `DomainInvalid`, and the single sign-on address refuses the same ranges the host never dials (link-local, multicast, reserved, broadcast and cloud metadata addresses).

### Changed

- Delivered as a signed package instead of being part of the Hostpanel image.
- A lost answer to a create is no longer reported as a refusal; the operation throws and the host retries it.
- The manifest lists the `provisioningPanel` capability and serves the `plesk` server module.
