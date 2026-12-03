# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows semantic versioning.

## [Unreleased]

## [1.4.0] - 2026-12-03

### Added

- Single account read: the plugin implements `IProvisioningPanelAccountPlugin` and declares the `provisioningPanelAccount`
  capability. The host reads one account by its reference: its status, its primary domain and the panel's address. An
  account Plesk positively does not hold is `NotFound`, and an answer that leaves it open throws so the host retries.
- Name check: the plugin implements `IProvisioningPanelAccountRulesPlugin` and declares the `provisioningPanelAccountRules`
  capability, so a blank user name or domain, or one the XML API cannot carry, is refused when an operator saves it and not
  when the order is provisioned. It sends nothing to Plesk.

### Changed

- The plugin is built on Hostpanel.Sdk 3.19.0, `plugin.json` names it in `sdkPackageVersion`, and `minHostVersion` is
  now 0.12.0, the first host release that ships it.

## [1.3.3] - 2026-11-25

### Fixed

- `minHostVersion` is now 0.10.0, the first host release that ships Hostpanel.Sdk 3.11.0 or newer. The marketplace refused 1.3.2 because 0.9.0 is lower than that, so an older host would have been offered a package it cannot load.

## [1.3.2] - 2026-11-25

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.3.1] - 2026-11-25

### Fixed

- A key Plesk refuses no longer ends in an exception for most operations. HTTP 401 and 403, and the error codes 1001, 1006,
  1010, 1011, 1012, 1029 and 11003 of the Plesk XML API documentation, are answered as a refusal with the reason
  `AccessDenied` by every operation: create, suspend, unsuspend, terminate, change package, change password, single
  sign-on, usage, the account listing, the package listing and the login details. One place reads the refusal, so the
  operations cannot disagree. The connection test still reports an authentication failure. The panel's own text is never logged.

### Changed

- The README explains that a Plesk session is bound to the browser's address, so `CallerIp` has to be right and a reverse
  proxy has to be among the host's trusted proxies, and lists the access error codes among the assumptions to verify.
- `minHostVersion` is now 0.9.0. The 1.3.0 entry named 0.8.0, but that host ships Hostpanel.Sdk 3.10.0, and a host refuses a
  plugin built on a newer SDK than its own, so 0.9.0 is the first host release that can load this plugin.

## [1.3.0] - 2026-11-21

### Added

- Package listing: the plugin implements `IProvisioningPanelPackagesPlugin` and declares the `provisioningPanelPackages`
  capability. Staff can pick one of the server's service plans when they map a product, with the disk, traffic, mailbox,
  database and domain quotas each plan sets. The plans come from `service-plan.get` with an empty filter, which is assumed to return the limits of every plan. A quota that is
  unlimited or missing is left out, and so is the inode quota, which Plesk does not have.
- Usage: the mailbox, database and domain quotas of the subscription are reported beside the disk and traffic quotas, read
  from the `limits` dataset the usage read already asks for, under the limit names `max_box`, `max_db` and `max_site`, which are assumed. No count in use is reported, because Plesk gives none in that
  answer.
- Single sign-on opens on the page the host names. A target path that is a path inside the panel is passed to the session
  entry page as `success_redirect_url`, which Plesk is assumed to accept as a relative path since 12.5 (see the README, assumptions to verify). A target that is not such
  a path (an address, a double slash, a `..` segment, a backslash or a control character) is ignored and the link opens the
  landing page, so the target cannot lead the browser out of the panel.

### Changed

- A create for a reseller account is refused, and the reseller level of the account listing is refused, instead of making
  or listing ordinary customers in their place. Reseller accounts are not implemented yet.

## [1.2.0] - 2026-11-21

### Changed

- The plugin is built on Hostpanel.Sdk 3.11.0.
- The address of the server is built by the SDK's `PanelServerAddress` and no longer by a copy in `PleskConnections`. The
  default port stays 8443, and a host name that carries a path, a query, credentials, a percent sign or white space still
  gives no connection, so nothing is sent.
- `minHostVersion` is now 0.8.0, the first host release that ships Hostpanel.Sdk 3.11.0. The plugin calls `PanelServerAddress`, which is new in 3.11.0, and an older host does not have it, so the call would fail there with a missing type error.

## [1.1.0] - 2026-11-20

### Added

- Usage: the disk in use and the disk and traffic quotas are read from `webspace.get` (`disk_usage` and `limits`), and
  the traffic of the current month from `webspace.get_traffic`, so the host can show and bill them. A quota Plesk reports
  as unlimited is left out.
- Account listing: every subscription of the server is listed in pages of 100 by ascending subscription id, with the
  customer's login as the reference, the domain and whether it is suspended, so the host can reconcile its services.
- Login details: the plugin implements `IProvisioningPanelLoginPlugin` and declares the `provisioningPanelLogin`
  capability. The client is shown the login, the domain, the server's address and the panel's sign-in address.
- The customer made at create carries the client's name and e-mail address, so Plesk notices and password resets reach the
  client. The login stands in for a missing name, and a name or address Plesk cannot carry is left out.
- Tests and a README section pin that servers and services saved by Hostpanel's built-in provider keep working: the key
  is read from the access hash only, a server with no saved port is reached on 8443, and the provisioning reference is
  the bare login the built-in provider stored.

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.10.0, because the login details contract came with 3.9.0.
- `minHostVersion` is 0.7.0 (it was 0.4.0). The plugin calls `IPanelTransport.CreateClient(PanelServerConnection)`, which
  needs SDK 3.7.0 and so a host of 0.5.0 or later, and it declares a capability only a host of 0.7.0 accepts. On an older
  host the call failed with a missing method. A test pins the value.
- A refusal of the system user password after the panel password changed is now an unfinished operation, so the host
  retries and sets both again. It was answered as a refusal, which left the two passwords different and the host stopped.
- The choice of the address a new subscription is hosted on is a rule of the Domain: the address staff entered when Plesk
  lists it, otherwise the first shared IPv4 address, then the first shared IPv6 address. An exclusive address is never
  picked on its own.
- When a customer owns more than one subscription, the one with the lowest id is the service's. A test pins it.
- The error codes 1007, 1013 and 1015 are checked against the Plesk XML API documentation, and their explanation says why
  a refusal with 1007 is still settled by asking Plesk what the account looks like.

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
