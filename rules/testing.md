# Testing

Tests come with the code, in the same change.

## One test project

`tests/Innovayse.Hostpanel.Plugins.<Name>.Tests` uses xUnit and FluentAssertions. Its folders mirror the source layers:

| Folder | What it covers |
|---|---|
| `Domain/` | lookups, addresses and error codes, as pure functions |
| `Application/` | the account operations, against the real Infrastructure code and a stand-in for the host transport |
| `Infrastructure/` | the HTTP client and the options, against an in-process stand-in server or handler |
| `Architecture/` | the layer rule, below |
| `Fixtures/` | the stand-ins and helpers, documented like any other code |

`PluginManifestTests` stays at the root of the test project.

## No network, no host, no mocks of our own code

- The panel is replaced by an in-process HTTP handler behind the host transport. A test never calls a real Plesk server and never needs real credentials.
- Do not mock our own types. Use the real class with a fake for the outside edge (the HTTP transport, the clock).
- Fixtures contain invented logins, domains and keys that cannot work anywhere.

## Tests every change keeps green

- The manifest test: `plugin.json` parses, its version equals the project version, its entry point is a panel plugin in the plugin assembly, it lists the `provisioningPanel` capability and its server modules are well formed.
- The behaviour tests: the idempotency promises of the SDK contract, failure paths, and that a secret or the panel's text never appears in a log, an exception message or a result.
- The architecture test (`Architecture/LayerDependencyTests`): Domain references neither Application nor Infrastructure; Application references no Infrastructure type except in the entry point, which composes the adapter; every type lives in a layer.

## Running

Needs the .NET 8 SDK only.

```bash
dotnet test
```

CI runs the same command with warnings as errors.
