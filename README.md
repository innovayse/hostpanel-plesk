# Hostpanel Plesk plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/plesk) |
[Discord](https://discord.gg/NfqTkyTgD)

Published and owned by Innovayse. Hosting account provisioning on [Plesk](https://www.plesk.com/) servers for [Hostpanel](https://github.com/innovayse/hostpanel), as an installable provisioning plugin. It is built only against the published [`Hostpanel.Sdk`](https://www.nuget.org/packages/Hostpanel.Sdk) package (pinned to 3.7.0), implements the SDK's `IProvisioningPanelPlugin` and does not reference the host.

## What it does

One Plesk customer and one subscription per service. The service's username is the customer's login, its system (FTP/SSH) user and the provisioning reference; the product's package names the Plesk service plan.

| Operation | How |
|---|---|
| Create | Adds the customer, then the subscription on the plan, on a shared address Plesk lists (the server's own address when Plesk holds it). A customer that already holds the username is never built on: it is answered `AlreadyApplied` with its subscription's domain, or with none, for the host to adopt or refuse. A refused subscription removes the customer this call made. |
| Suspend and unsuspend | Disables or re-enables the customer, which carries its subscription. A customer already as asked is a success. |
| Terminate | Deletes the customer with its subscription. A customer Plesk positively reports gone is `AlreadyApplied`. |
| Change package | Looks the plan up by name and switches the subscription to it. A plan Plesk does not have is refused as `PackageUnknown`. |
| Change password | Sets the password of the panel customer and of the subscription's system user together. |
| Single sign-on | Opens a Plesk session bound to the browser's address and returns the session entry link. A missing, loopback or unspecified address is refused, because Plesk would not accept the session. |
| Test connection | Reads the server statistics with the saved key: version and customer count. |
| Usage and listing | Answer `NotSupported`; the host stops offering them for Plesk servers. |

A refusal Plesk gives is an outcome. When Plesk cannot be reached, answers an HTTP error, or answers in a way that leaves the state of the account open, the operation throws and the host retries it. Plesk's own text, logins, domains and keys never reach a result, a log line or an exception message.

## Server settings

The plugin has no settings of its own. Each Plesk server in Hostpanel carries them:

| Server field | Meaning |
|---|---|
| Host name | The address Plesk answers on. |
| Port | The port of the XML API and the panel. Plesk's default `8443` is used when the server has none saved. |
| Use SSL | `https` or plain `http`; the server's saved choice. |
| Access hash | The Plesk secret key, sent in the `KEY` header. Create it for the address Hostpanel connects from. |
| IP address | Preferred address for new subscriptions. It is used only when Plesk lists it, because a node behind NAT knows only its private address. |

## Servers and services saved by Hostpanel's built-in provider

A Plesk server and its services saved before this plugin keep working with no change to their records:

- The Plesk key stays in the server's access hash. The user name, API token and account id of the row are not read.
- The built-in provider kept no port per server and always used HTTPS, so such a server has no saved port and **Use SSL** on. The plugin then talks to port 8443. A server whose Plesk answered on another port through the old `Provisioning:PleskPort` setting needs that port saved in its **Port** field.
- A service's provisioning reference is the customer's login, the same bare username the built-in provider stored, so suspend, unsuspend, terminate, change package, change password and single sign-on find the account by it.

## How it talks to the host

The plugin takes the SDK's `IPanelTransport` and sends every request on the client it creates, so the host's address guard, timeouts and no retry rule apply. It never builds its own `HttpClient`.

## Install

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
assets/icon.svg                                the plugin icon named by "icon" in plugin.json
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

The Plesk logo in `assets/icon.svg` and in the marketplace images is the official negative logo published at https://www.plesk.com/brand/ (the brand guidelines and the logo download), with its shapes and colours unaltered and the clear space the guidelines ask for kept around it. The Plesk name and logo belong to their owner. They are used here only to identify the integration, and they do not mean Plesk endorses this plugin. The plugin is released under the licence below, which does not cover the logo.

## Licence

GNU Affero General Public License v3.0 or later, the same as Hostpanel, because the code comes from it. Copyright Innovayse, portions copyright the Hostpanel contributors. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
