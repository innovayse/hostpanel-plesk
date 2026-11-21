using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Contract tests: the built plugin is exercised through the SDK's public types and the services a host offers
/// (<see cref="IConfiguration"/>, <see cref="ILogger{TCategoryName}"/>, <see cref="IPanelTransport"/>) and nothing
/// else, so a dependency on host internals shows up here and not in an installation.
/// </summary>
public sealed class PluginContractTests
{
    /// <summary>
    /// The plugin can be built from what a host offers a plugin constructor, the way the host builds
    /// it.
    /// </summary>
    [Fact]
    public void Plugin_IsActivatedFromConfigurationLoggerAndTransport()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IPanelTransport>(new StubPanelTransport(new ScriptedPleskHandler()));
        using var provider = services.BuildServiceProvider();

        var plugin = ActivatorUtilities.CreateInstance(provider, typeof(PleskProvisioningProvider));

        plugin.Should().BeAssignableTo<IProvisioningPlugin>();
        plugin.Should().BeAssignableTo<IProvisioningPanelPlugin>();
        plugin.Should().BeAssignableTo<IProvisioningPanelLoginPlugin>();
        plugin.Should().BeAssignableTo<IProvisioningPanelPackagesPlugin>();
    }

    /// <summary>The plugin builds no HTTP client of its own: it asks the transport for one per request.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Plugin_AsksTheTransportForEveryClient()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ServerStat);

        await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);

        harness.Transport.ClientsCreated.Should().Be(1);
    }

    /// <summary>
    /// The plugin assembly compiles against SDK 3 and names no host assembly or HTTP library of its
    /// own.
    /// </summary>
    [Fact]
    public void PluginAssembly_ReferencesTheSdkAndNoHostAssembly()
    {
        var references = typeof(PleskProvisioningProvider).Assembly.GetReferencedAssemblies();

        references.Should().Contain(reference => reference.Name == "Hostpanel.Sdk" && reference.Version!.Major == 3);
        references.Should().NotContain(reference => reference.Name!.StartsWith("Innovayse.Hostpanel",
            StringComparison.Ordinal));
        references.Should().NotContain(reference => reference.Name == "Microsoft.Extensions.Http"
            || reference.Name == "Polly.Core");
    }
}
