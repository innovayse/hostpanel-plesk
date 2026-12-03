# Hostpanel Plesk plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/plesk) |
[Discord](https://discord.gg/NfqTkyTgD)

Published and owned by Innovayse. Hosting account provisioning on [Plesk](https://www.plesk.com/) servers for [Hostpanel](https://github.com/innovayse/hostpanel), as an installable provisioning plugin. It is built only against the published [`Hostpanel.Sdk`](https://www.nuget.org/packages/Hostpanel.Sdk) package (pinned to 3.19.0), implements the SDK's `IProvisioningPanelPlugin` and does not reference the host.

## What it does

One Plesk customer and one subscription per service. The service's username is the customer's login, its system (FTP/SSH) user and the provisioning reference; the product's package names the Plesk service plan.

| Operation | How |
|---|---|
| Create | Adds the customer with the client's name and e-mail address (the login stands in for a missing name, and an address Plesk cannot carry is left out), then the subscription on the plan, on a shared address Plesk lists (the server's own address when Plesk holds it). A customer that already holds the username is never built on: it is answered `AlreadyApplied` with its subscription's domain, or with none, for the host to adopt or refuse. A refused subscription removes the customer this call made. |
| Suspend and unsuspend | Disables or re-enables the customer, which carries its subscription. A customer already as asked is a success. |
| Terminate | Deletes the customer with its subscription. A customer Plesk positively reports gone is `AlreadyApplied`. |
| Change package | Looks the plan up by name and switches the subscription to it. A plan Plesk does not have is refused as `PackageUnknown`. |
| Change password | Sets the password of the panel customer, then of the subscription's system user. A refusal of the first step changed nothing and is answered as a refusal. A refusal of the second step leaves the account half way (Plesk has no call that changes both, and the old password is not known to undo the first), so the call throws as an unfinished operation and the host's retry sets both again. |
| Single sign-on | Opens a Plesk session bound to the browser's address and returns the session entry link. A missing, loopback or unspecified address is refused, because Plesk would not accept the session. A target path from the host that is a path inside the panel is passed as `success_redirect_url`, so the link opens on that page. Any other target is ignored and the link opens the landing page. |
| Test connection | Reads the server statistics with the saved key: version and customer count. |
| Usage | Reads the disk in use (the parts Plesk itemises, in bytes), the disk quota and the traffic quota of the primary subscription from `webspace.get` with the `disk_usage` and `limits` datasets, and the traffic of the current month (UTC, in plus out, every service) from `webspace.get_traffic`. The mailbox, database and domain quotas come from the same `limits` dataset. A quota Plesk reports as unlimited is left out, and no count in use is reported for mailboxes, databases or domains, because Plesk gives none in that answer. |
| Account listing | Reads every subscription of the server with `webspace.get` and an empty filter, and returns them in pages of 100 by ascending subscription id. The cursor is the last id of the page, so subscriptions made or removed between two pages never repeat or skip an account. Plesk cannot page its answer, so each page reads it whole, up to 16 MiB. The reference of an account is its customer's login. |
| Package listing | Lists the service plans of the server with `service-plan.get` and an empty filter, with the disk, traffic, mailbox, database and domain quotas each plan sets. A quota that is unlimited or missing is left out, and so is the inode quota, which Plesk does not have. Needs a host that reads the `provisioningPanelPackages` capability (SDK 3.11.0). |
| Account read | Reads one customer and its primary subscription: status, domain and the panel's address. The package is not reported. |
| Name check | Refuses a blank user name or domain, or one the XML API cannot carry, before an order is provisioned. Nothing is sent to Plesk. |
| Login details | Answers the customer's login, the domain of its primary subscription, the server's address and the panel's sign-in address. Plesk never reveals a stored password, so none is given. Needs a host that reads the `provisioningPanelLogin` capability (SDK 3.9.0). |

A refusal Plesk gives is an outcome. When Plesk cannot be reached, answers an HTTP error, or answers in a way that leaves the state of the account open, the operation throws and the host retries it. Plesk's own text, logins, domains and keys never reach a result, a log line or an exception message.

## More than one subscription

A service owns one subscription, made at create. When a customer holds more than one (an operator added one in Plesk), the plugin treats the one with the lowest id, the oldest, as the service's: login details, usage and the `AlreadyApplied` answer of a repeated create all read it.

## Error codes

The codes the plugin acts on are checked against the code tables of the Plesk XML API documentation: `1007` (inserted data already exists), `1013` (object does not exist) and `1015` (object owner not found). Plesk also answers `1007` for a prohibited domain name, and the reply does not tell the two apart, so a refusal with that code is never read as "the customer exists": the plugin asks Plesk what the account looks like and answers from that.

## Not in this plugin yet

Reseller accounts (a create or a listing for the reseller level is refused, because suspend, terminate, package change and sign-in act on customers and would silently skip a reseller), additional domains and aliases, WP Toolkit, SSL certificates, per plan overrides, DNS and mail records, backups and licence information are not implemented. The SDK now has the slots they need (`IProvisioningPanelResellerPlugin`, client service tabs, routes and the service connection call), but each needs a Plesk server to verify its XML or REST calls against, which this plugin has not had yet. They stay open in the repository's issues.

## Restricted secret keys

The plugin sends whatever secret key the server holds and asks for nothing the key's owner cannot do: customer, subscription, plan and session calls. A key made by a reseller instead of the administrator works for the customers that reseller owns, and a call outside its scope answers a Plesk refusal that this plugin reads as access denied (error codes 1006 and 1010 or HTTP 403). Create such a key in Plesk with `plesk bin secret_key -c -ip-address <host address> -description <text>` run as that reseller's session, and prefer it to the administrator's key, which is root equivalent. This has not been run against a live server.

## Assumptions to verify

These were written from the Plesk XML API documentation and have not been run against a live Plesk server yet. Check each one before relying on it.

- Plesk accepts a relative path in `success_redirect_url` on the session entry page since 12.5.
- The limit names are `max_box` (mailboxes), `max_db` (databases) and `max_site` (domains).
- `service-plan.get` with an empty filter returns the limits of every plan.
- A key Plesk refuses is told by HTTP 401 or 403, or by one of the error codes 1001 (authentication failed), 1006 (permission denied), 1010 (access to the panel denied), 1011 (account disabled), 1012 (locked login), 1029 (unknown authentication method) or 11003 (secret key validation failed), taken from the reduced list of error codes of the Plesk XML API documentation. Every operation answers it as an access refusal. The list is not confirmed against a live server, and a refusal with another code is reported as `Other`.

## Single sign-on and the caller's address

Plesk binds the session that `server.create_session` opens to the address of the browser, so the link only works from that address. Hostpanel sends the address it resolved for the visitor as `CallerIp`. When Hostpanel runs behind a reverse proxy or a CDN, list that proxy in the host's trusted proxies, otherwise `CallerIp` is the proxy's address (or empty, or a loopback address), the plugin refuses the link (an address no browser can have) or Plesk rejects the session when the visitor opens it. A private address is bound as given and logged as a warning, since a private network is legitimate but an untrusted proxy looks the same.

## Server settings

The plugin has no settings of its own. Each Plesk server in Hostpanel carries them:

| Server field | Meaning |
|---|---|
| Host name | The address Plesk answers on. |
| Port | The port of the XML API and the panel. Plesk's default `8443` is used when the server has none saved. |
| Use SSL | `https` or plain `http`; the server's saved choice. |
| Access hash | The Plesk secret key, sent in the `KEY` header. Create it for the address Hostpanel connects from. |
| IP address | Preferred address for new subscriptions. It is used only when Plesk lists it, because a node behind NAT knows only its private address. Otherwise the first shared IPv4 address Plesk lists is used, then the first shared IPv6 address. An exclusive address is never picked on its own. |

## Servers and services saved by Hostpanel's built-in provider

A Plesk server and its services saved before this plugin keep working with no change to their records:

- The Plesk key stays in the server's access hash. The user name, API token and account id of the row are not read.
- The built-in provider kept no port per server and always used HTTPS, so such a server has no saved port and **Use SSL** on. The plugin then talks to port 8443. A server whose Plesk answered on another port through the old `Provisioning:PleskPort` setting needs that port saved in its **Port** field.
- A service's provisioning reference is the customer's login, the same bare username the built-in provider stored, so suspend, unsuspend, terminate, change package, change password and single sign-on find the account by it.

## How it talks to the host

The plugin takes the SDK's `IPanelTransport` and sends every request on the client it creates, so the host's address guard, timeouts and no retry rule apply. It never builds its own `HttpClient`.

## Install

Needs Hostpanel 0.12.0 or later, the first host release that ships SDK 3.19.0. The plugin is built on it and calls: the plugin calls the transport's per server client (SDK 3.7.0), builds the server address with `PanelServerAddress` (SDK 3.11.0) and declares the login details capability (SDK 3.9.0). It also declares the account (SDK 3.15.0) and account rules (SDK 3.19.0) capabilities.

1. Download `plesk-<version>.zip` and its `.sha256` file from the plugin page on the [plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/plesk). The signing key id and its public key are published with the download. Check the download first: `sha256sum -c plesk-<version>.zip.sha256`.
2. Make the server trust that key. Add the public key under `PluginSigning:OperatorKeys`, for example with environment variables, then restart:

   ```text
   PluginSigning__OperatorKeys__0__KeyId=<key id published with the download>
   PluginSigning__OperatorKeys__0__PublicKey=<public key published with the download>
   ```

3. In the admin panel open **Plugins**, upload the zip, then restart the server from the banner.
4. Open **Integrations**, find Plesk and enable it.

## Develop

Needs the .NET 8 SDK and nothing else: no Hostpanel checkout, no running host and no Plesk server. Plesk is replaced by an in-process stand-in behind the transport in the tests.

```bash
dotnet build -c Release
dotnet test -c Release --no-build
```

Layout:

```text
src/Innovayse.Hostpanel.Plugins.Plesk/         the plugin project: Domain, Application, Infrastructure
tests/Innovayse.Hostpanel.Plugins.Plesk.Tests/ tests that mirror the layers, plus the architecture test
plugin.json                                    manifest version 2
assets/icon.png                                the plugin icon named by "icon" in plugin.json
screenshots/                                   the images the marketplace shows, shipped in the package
design/                                        the editable sources of the images (not packaged)
scripts/package.sh                             stages the folder that is signed and zipped
rules/                                         the house rules, read them before a change
.github/workflows/                             ci.yml and release.yml
```

Dependencies point inward only: Infrastructure uses Application and Domain, Application uses Domain. See [CONTRIBUTING.md](CONTRIBUTING.md) and [rules/README.md](rules/README.md).

## Signing and release

1. Bump `version` in `plugin.json` and `Version` in `src/Innovayse.Hostpanel.Plugins.Plesk/Innovayse.Hostpanel.Plugins.Plesk.csproj` (a test fails when they differ) and add a `CHANGELOG.md` section headed `## [X.Y.Z]` with at least 10 characters of notes.
2. Merge, then push a tag `v<version>` that equals the manifest version.
3. `release.yml` builds and tests without any secret, then a second job in the protected `release` environment signs the staged folder and attaches the signed zip and its checksum to a GitHub release. A last job uploads that zip to the plugin marketplace.

One-time repository setup: the `release` environment (restricted to `v*` tags, with a reviewer), the secrets `PLUGIN_SIGNING_KEY`, `PLUGIN_SIGNING_KEY_ID` and `HOSTPANEL_PLUGINS_API_KEY`, and the variables `HOSTPANEL_SIGNER_REF` and `HOSTPANEL_PLUGINS_API_URL`. The plugin id `plesk` must be reserved under the official publisher first. The private key is never committed.

## Brand assets

The plugin icon `assets/icon.png` is the official square Plesk app icon, unaltered. The marketplace images show the official negative logo published at https://www.plesk.com/brand/ (the brand guidelines and the logo download), with its shapes and colours unaltered and the clear space the guidelines ask for kept around it. The Plesk name and logo belong to their owner. They are used here only to identify the integration, and they do not mean Plesk endorses this plugin. The plugin is released under the licence below, which does not cover the logo.

## Licence

GNU Affero General Public License v3.0 or later, the same as Hostpanel, because the code comes from it. Copyright Innovayse, portions copyright the Hostpanel contributors. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
