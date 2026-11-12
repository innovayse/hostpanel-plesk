using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// The host's transport as the plugin sees it: a client with no base address, wired to a stand-in
/// handler.
/// </summary>
public sealed class StubPanelTransport : IPanelTransport
{
    /// <summary>The handler every client sends its requests to.</summary>
    private readonly HttpMessageHandler _handler;

    /// <summary>Initializes a new instance of the <see cref="StubPanelTransport"/> class.</summary>
    /// <param name="handler">The handler every client sends its requests to.</param>
    public StubPanelTransport(HttpMessageHandler handler)
    {
        _handler = handler;
    }

    /// <summary>Gets the server the plugin last asked a client for, or <see langword="null"/> for none.</summary>
    public PanelServerConnection? LastServer { get; private set; }

    /// <summary>Gets how many clients the plugin asked for.</summary>
    public int ClientsCreated { get; private set; }

    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        ClientsCreated++;
        return new HttpClient(_handler, disposeHandler: false);
    }

    /// <inheritdoc/>
    public HttpClient CreateClient(PanelServerConnection server)
    {
        LastServer = server;
        return CreateClient();
    }
}
