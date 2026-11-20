using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// Builds the plugin the way the host does, over a stand-in Plesk server, and holds the values the tests
/// send.
/// </summary>
public sealed class PleskHarness
{
    /// <summary>The key the scripted tests give the server; it cannot work anywhere.</summary>
    public const string Key = "test-key";

    /// <summary>The login every test account has.</summary>
    public const string Login = "testuser";

    /// <summary>The password every create sends; it carries characters XML must escape.</summary>
    public const string Password = "pass<123>&";

    /// <summary>Initializes a new instance of the <see cref="PleskHarness"/> class over a handler.</summary>
    /// <param name="handler">The stand-in Plesk server.</param>
    /// <param name="clock">The clock the plugin reads, or null for the system clock.</param>
    public PleskHarness(RecordingHandler handler, TimeProvider? clock = null)
    {
        Handler = handler;
        Transport = new StubPanelTransport(handler);
        Logger = new CapturingLogger<PleskProvisioningProvider>();
        Plugin = new PleskProvisioningProvider(new ConfigurationBuilder().Build(), Logger, Transport,
            clock ?? TimeProvider.System);
    }

    /// <summary>Gets the stand-in Plesk server.</summary>
    public RecordingHandler Handler { get; }

    /// <summary>Gets the transport the plugin sends its requests through.</summary>
    public StubPanelTransport Transport { get; }

    /// <summary>Gets the logger the plugin writes to.</summary>
    public CapturingLogger<PleskProvisioningProvider> Logger { get; }

    /// <summary>Gets the plugin under test.</summary>
    public PleskProvisioningProvider Plugin { get; }

    /// <summary>Builds a harness over a scripted server that will send the given bodies in order.</summary>
    /// <param name="replies">The bodies, one per expected request.</param>
    /// <returns>The harness; its <see cref="Handler"/> is the scripted server.</returns>
    public static PleskHarness Scripted(params string[] replies)
    {
        return Build(null, replies);
    }

    /// <summary>Builds a harness over a scripted server, with a clock that reads one moment.</summary>
    /// <param name="now">The moment the plugin's clock reads.</param>
    /// <param name="replies">The bodies, one per expected request.</param>
    /// <returns>The harness; its <see cref="Handler"/> is the scripted server.</returns>
    public static PleskHarness ScriptedAt(DateTimeOffset now, params string[] replies)
    {
        return Build(new FixedTimeProvider(now), replies);
    }

    /// <summary>Builds the server the host would send with a call.</summary>
    /// <param name="key">The Plesk key, or null for a server with none saved.</param>
    /// <param name="ipAddress">The server's own address, or null.</param>
    /// <param name="port">The saved port, or null for the plugin's default.</param>
    /// <returns>The server connection.</returns>
    public static PanelServerConnection Server(string? key = Key, string? ipAddress = "10.0.0.5", int? port = null)
    {
        return new PanelServerConnection(1, "node-1", "plesk.example.com", ipAddress, port, true, null, key, null);
    }

    /// <summary>Builds the account of a service on the default server.</summary>
    /// <param name="key">The Plesk key of the server.</param>
    /// <returns>The server and the service whose reference is <see cref="Login"/>.</returns>
    public static PanelAccountContext Account(string? key = Key)
    {
        return new PanelAccountContext(Server(key), new PanelService(7, Login));
    }

    /// <summary>Builds the create every provision test sends.</summary>
    /// <param name="server">The server to create it on.</param>
    /// <returns>The create context.</returns>
    public static PanelCreateAccountContext Create(PanelServerConnection? server = null)
    {
        return new PanelCreateAccountContext(
            server ?? Server(),
            new PanelService(7, null),
            new PanelClientRef("client-1", "client@example.com", "A Client"),
            new PanelPackage("Default Domain"),
            "example.com",
            Login,
            Password);
    }

    /// <summary>Builds a harness over a scripted server.</summary>
    /// <param name="clock">The clock the plugin reads, or null for the system clock.</param>
    /// <param name="replies">The bodies, one per expected request.</param>
    /// <returns>The harness; its <see cref="Handler"/> is the scripted server.</returns>
    private static PleskHarness Build(TimeProvider? clock, string[] replies)
    {
        var handler = new ScriptedPleskHandler();
        foreach (var reply in replies)
        {
            handler.Enqueue(reply);
        }

        return new PleskHarness(handler, clock);
    }
}
