using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests;

/// <summary>
/// Tests for <c>plugin.json</c>, read the way the host reads it: the SDK's <see cref="PluginManifest"/> with
/// case-insensitive names and camel case enum names. They pin what an installation relies on: the plugin id its stored
/// settings are keyed by, the server module it serves and the capability it declares.
/// </summary>
public sealed class PluginManifestTests
{
    /// <summary>The JSON options the host deserialises manifests with.</summary>
    private static readonly JsonSerializerOptions HostJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The smallest side, in pixels, the official app icon may have.</summary>
    private const int MinIconSide = 32;

    /// <summary>Reads the manifest that ships with the plugin.</summary>
    /// <returns>The parsed manifest.</returns>
    private static PluginManifest ReadManifest()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(json, HostJsonOptions)!;
    }

    /// <summary>The id, the type and the manifest version are the ones the installation is built on.</summary>
    [Fact]
    public void Manifest_IsAVersion2ProvisioningPluginWithTheOriginalId()
    {
        var manifest = ReadManifest();

        manifest.ManifestVersion.Should().Be(2);
        manifest.Id.Should().Be("plesk", "stored settings and plugin data are keyed by this id");
        manifest.Id.Should().Be(PleskProvisioningProvider.PluginId);
        manifest.Type.Should().Be(PluginType.Provisioning);
        manifest.SdkVersion.Should().Be("1.0", "the host accepts exactly this manifest level today");
        manifest.Author.Should().Be("Innovayse");
    }

    /// <summary>The manifest version is the assembly version, so a release cannot ship one without the other.</summary>
    [Fact]
    public void Manifest_VersionEqualsTheAssemblyVersion()
    {
        var manifest = ReadManifest();
        var assemblyVersion = typeof(PleskProvisioningProvider).Assembly.GetName().Version!;

        manifest.Version.Should().Be($"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}");
    }

    /// <summary>
    /// The entry point names a public type of the plugin assembly that implements the panel
    /// contract.
    /// </summary>
    [Fact]
    public void Manifest_EntryPointIsAPanelPluginInThePluginAssembly()
    {
        var manifest = ReadManifest();

        var entry = typeof(PleskProvisioningProvider).Assembly.GetType(manifest.EntryPoint, throwOnError: false);

        entry.Should().NotBeNull();
        entry!.IsPublic.Should().BeTrue();
        typeof(IProvisioningPlugin).IsAssignableFrom(entry).Should().BeTrue();
        typeof(IProvisioningPanelPlugin).IsAssignableFrom(entry).Should().BeTrue();
        typeof(IProvisioningPanelLoginPlugin).IsAssignableFrom(entry).Should().BeTrue();
        typeof(IProvisioningPanelPackagesPlugin).IsAssignableFrom(entry).Should().BeTrue();
    }

    /// <summary>The manifest lists the capabilities the class implements, and the list agrees with the code.</summary>
    [Fact]
    public void Manifest_ListsTheCapabilitiesTheClassImplements()
    {
        var manifest = ReadManifest();

        manifest.Capabilities.Should().Equal(
            PluginCapabilities.ProvisioningPanel,
            PluginCapabilities.ProvisioningPanelLogin,
            PluginCapabilities.ProvisioningPanelPackages,
            PluginCapabilities.ProvisioningPanelAccount,
            PluginCapabilities.ProvisioningPanelAccountRules);
    }

    /// <summary>
    /// The server modules are well formed and include the module id the host sends Plesk servers
    /// under.
    /// </summary>
    [Fact]
    public void Manifest_ServesTheWellFormedPleskServerModule()
    {
        var manifest = ReadManifest();

        PluginServerModules.Validate(manifest.ServerModules).Should().BeEmpty();
        manifest.ServerModules.Should().Equal("plesk");
    }

    /// <summary>The plugin has no settings of its own: the credentials belong to each server.</summary>
    [Fact]
    public void Manifest_DeclaresNoSettings()
    {
        var manifest = ReadManifest();

        manifest.GetSettings().Should().BeEmpty();
        manifest.Fields.Should().BeEmpty();
    }

    /// <summary>The manifest opens no endpoints: a panel plugin answers the host's calls only.</summary>
    [Fact]
    public void Manifest_DeclaresNoEndpointsAndNoExternalOrigins()
    {
        var manifest = ReadManifest();

        manifest.Capabilities.Should().NotContain(PluginCapabilities.Endpoints);
        manifest.ExternalOrigins.Should().BeEmpty();
    }

    /// <summary>
    /// The manifest names an icon inside the package and a hex colour for the fallback block, and the icon file ships
    /// and is the brand's official square app icon: a PNG (by its signature) whose width equals its height and is at
    /// least <see cref="MinIconSide"/> pixels, so it stays readable at small sizes and on dark backgrounds.
    /// </summary>
    [Fact]
    public void Manifest_IconIsTheOfficialSquarePngInsideThePackage()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "plugin.json")));
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        icon.Should().Be("assets/icon.png");
        manifest.RootElement.GetProperty("color").GetString().Should().MatchRegex("^#[0-9a-fA-F]{6}$");

        var path = Path.Combine(AppContext.BaseDirectory, icon!);
        File.Exists(path).Should().BeTrue("The icon named by plugin.json must ship beside the manifest.");

        var bytes = File.ReadAllBytes(path);
        bytes.Take(PngSignature.Length).Should().Equal(PngSignature, "the icon must be a PNG image");

        // The IHDR chunk follows the 8-byte signature and the 8-byte chunk header; width then height, big endian.
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        width.Should().Be(height, "the official app icon is square");
        width.Should().BeGreaterThanOrEqualTo(MinIconSide);
    }

    /// <summary>
    /// The class implements the login details contract its second capability promises, so the host never finds a
    /// declared capability missing.
    /// </summary>
    [Fact]
    public void EntryPoint_ImplementsTheLoginContract_ThatTheManifestDeclares()
    {
        var manifest = ReadManifest();

        manifest.Capabilities.Should().Contain(PluginCapabilities.ProvisioningPanelLogin);
        typeof(IProvisioningPanelLoginPlugin).IsAssignableFrom(typeof(PleskProvisioningProvider)).Should().BeTrue();
    }

    /// <summary>The class implements the account read and the name check its two new capabilities promise.</summary>
    [Fact]
    public void EntryPoint_ImplementsTheAccountContracts_ThatTheManifestDeclares()
    {
        typeof(IProvisioningPanelAccountPlugin).IsAssignableFrom(typeof(PleskProvisioningProvider)).Should().BeTrue();
        typeof(IProvisioningPanelAccountRulesPlugin).IsAssignableFrom(typeof(PleskProvisioningProvider)).Should().BeTrue();
    }

    /// <summary>
    /// The plugin asks the transport for the client of a server (SDK 3.7.0), builds the server address with
    /// <c>PanelServerAddress</c> (SDK 3.11.0), and declares the login capability (SDK 3.9.0) and the account and account rules capabilities (SDK 3.15.0 and 3.19.0), so it needs a host that
    /// ships the SDK that has all three, and it is built on SDK 3.19.0, whose first host release is 0.12.0. An older host would throw <see cref="MissingMethodException"/> or refuse the manifest.
    /// </summary>
    [Fact]
    public void Manifest_RequiresTheFirstHostThatReadsTheDeclaredCapabilities()
    {
        var manifest = ReadManifest();

        manifest.MinHostVersion.Should().Be("0.12.0");
        manifest.SdkPackageVersion.Should().Be("3.19.0");
    }
}
