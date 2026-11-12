using System.Net;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;

/// <summary>
/// Client for the Plesk XML API (<c>/enterprise/control/agent.php</c>), one server per call, sending every request on a
/// client the host's <see cref="IPanelTransport"/> creates.
/// </summary>
/// <remarks>
/// <para>
/// A write answers whether Plesk accepted it and a read answers a <see cref="PleskLookup{T}"/>, so the plugin decides
/// what a refusal means. Plesk's own error text is never read into an answer or a log line: it can carry a customer's
/// login or domain, and the error code is enough to act on.
/// </para>
/// <para>
/// A transport failure, an HTTP error, or a body that is not a Plesk reply throws <see cref="PleskApiException"/>: the
/// outcome is then unknown, and a failed read must never convince a caller that an account is gone.
/// </para>
/// </remarks>
internal sealed class PleskApiClient : IPleskApi
{
    /// <summary>
    /// The most bytes of one reply the client buffers, 1 MiB. Every reply the plugin asks for is a few kilobytes (one
    /// customer, one subscription, one plan, the statistics, the address list of one node); anything past this is a
    /// misbehaving or hostile endpoint, and it is refused instead of being held in memory.
    /// </summary>
    public const int MaxResponseBytes = 1024 * 1024;

    /// <summary>
    /// How long, in seconds, a reply may take to arrive once its headers have. The headers have their own deadline; a
    /// body that stalls would otherwise wait for ever. Replies are small, so a minute is far beyond a healthy one.
    /// </summary>
    public const int DefaultBodyTimeoutSeconds = 60;

    /// <summary>How long the headers of a reply may take to arrive.</summary>
    private static readonly TimeSpan HeadersTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The path of the XML API on a Plesk server.</summary>
    private const string AgentPath = "/enterprise/control/agent.php";

    /// <summary>The header the secret API key travels in.</summary>
    private const string KeyHeader = "KEY";

    /// <summary>The media type Plesk expects a packet in.</summary>
    private const string XmlMediaType = "text/xml";

    /// <summary>The address type Plesk gives an IP every subscription may share.</summary>
    private const string SharedIpType = "shared";

    /// <summary>The hosting type of a subscription with a web space.</summary>
    private const string VirtualHostingType = "vrt_hst";

    /// <summary>The host's door to the network: every request is sent on a client it creates.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>Records failed calls without the panel's own text.</summary>
    private readonly ILogger _logger;

    /// <summary>How long a reply may take to arrive once its headers have.</summary>
    private readonly TimeSpan _bodyTimeout;

    /// <summary>Sends the requests and reads the bodies, with the deadlines running on the system clock.</summary>
    private readonly PluginHttp _pluginHttp = new(TimeProvider.System);

    /// <summary>Initializes a new instance of the <see cref="PleskApiClient"/> class with the default body
    /// deadline.</summary>
    /// <param name="transport">The host's door to the network: every request is sent on a client it creates.</param>
    /// <param name="logger">Records failed calls without the panel's own text.</param>
    public PleskApiClient(IPanelTransport transport, ILogger logger)
        : this(transport, logger, TimeSpan.FromSeconds(DefaultBodyTimeoutSeconds))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PleskApiClient"/> class.</summary>
    /// <param name="transport">The host's door to the network: every request is sent on a client it creates.</param>
    /// <param name="logger">Records failed calls without the panel's own text.</param>
    /// <param name="bodyTimeout">How long a reply may take to arrive once its headers have.</param>
    public PleskApiClient(IPanelTransport transport, ILogger logger, TimeSpan bodyTimeout)
    {
        _transport = transport;
        _logger = logger;
        _bodyTimeout = bodyTimeout;
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<PleskServerInfo>> GetServerInfoAsync(PleskConnection connection, CancellationToken ct)
    {
        var reply = await SendAsync(connection, new XElement("server", new XElement("get", new XElement("stat"))), ct);
        if (!reply.IsSuccess)
        {
            return PleskLookup<PleskServerInfo>.Unknown;
        }

        // An accepted request without the statistics is not the answer of a Plesk server's API.
        if (reply.Result?.Element("stat") is not { } stat)
        {
            throw PleskApiException.NotAReply();
        }

        var count = int.TryParse(stat.Element("objects")?.Element("clients")?.Value, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var clients)
            ? clients
            : 0;
        return PleskLookup<PleskServerInfo>.Found(new PleskServerInfo(count,
            stat.Element("version")?.Element("plesk_version")?.Value));
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<PleskCustomer>> FindCustomerAsync(PleskConnection connection, string login,
        CancellationToken ct)
    {
        var reply = await SendAsync(connection, Customer("get", ByLogin(login), new XElement("dataset",
            new XElement("gen_info"))), ct);
        if (!reply.IsSuccess)
        {
            return reply.ErrorCode == PleskErrorCodes.ObjectNotFound ? PleskLookup<PleskCustomer>.NotFound
                : PleskLookup<PleskCustomer>.Unknown;
        }

        var info = reply.Result?.Element("data")?.Element("gen_info");
        if (info?.Element("login")?.Value is not { } found
            || !int.TryParse(info.Element("status")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out var status))
        {
            return PleskLookup<PleskCustomer>.Unknown;
        }

        return PleskLookup<PleskCustomer>.Found(new PleskCustomer(found, status != (int)PleskCustomerStatus.Active));
    }

    /// <inheritdoc/>
    public async Task<bool> AddCustomerAsync(PleskConnection connection, string login, string password,
        CancellationToken ct)
    {
        var operation = Customer(
            "add",
            new XElement(
                "gen_info",
                new XElement("pname", login),
                new XElement("login", login),
                new XElement("passwd", password)));
        return (await SendAsync(connection, operation, ct)).IsSuccess;
    }

    /// <inheritdoc/>
    public Task<bool> SetCustomerSuspendedAsync(PleskConnection connection, string login, bool suspended,
        CancellationToken ct)
    {
        var status = suspended ? PleskCustomerStatus.DisabledByAdmin : PleskCustomerStatus.Active;
        return SetCustomerAsync(connection, login, new XElement("status", (int)status), ct);
    }

    /// <inheritdoc/>
    public Task<bool> SetCustomerPasswordAsync(PleskConnection connection, string login, string password,
        CancellationToken ct)
    {
        return SetCustomerAsync(connection, login, new XElement("passwd", password), ct);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteCustomerAsync(PleskConnection connection, string login, CancellationToken ct)
    {
        return (await SendAsync(connection, Customer("del", ByLogin(login)), ct)).IsSuccess;
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<PleskSubscription>> FindSubscriptionAsync(PleskConnection connection,
        string ownerLogin, CancellationToken ct)
    {
        var operation = new XElement(
            "webspace",
            new XElement(
                "get",
                new XElement("filter", new XElement("owner-login", ownerLogin)),
                new XElement("dataset", new XElement("gen_info"))));
        var reply = await SendAsync(connection, operation, ct);
        if (!reply.IsSuccess)
        {
            return reply.ErrorCode is PleskErrorCodes.ObjectNotFound or PleskErrorCodes.OwnerNotFound
                ? PleskLookup<PleskSubscription>.NotFound
                : PleskLookup<PleskSubscription>.Unknown;
        }

        if (reply.Result is not { } result)
        {
            return PleskLookup<PleskSubscription>.Unknown;
        }

        // A customer with no subscription is answered "ok" with no id at all.
        if (result.Element("id")?.Value is not { } idText)
        {
            return PleskLookup<PleskSubscription>.NotFound;
        }

        return int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            && result.Element("data")?.Element("gen_info")?.Element("name")?.Value is { } domain
            ? PleskLookup<PleskSubscription>.Found(new PleskSubscription(id, domain))
            : PleskLookup<PleskSubscription>.Unknown;
    }

    /// <inheritdoc/>
    public async Task<PleskCommandResult> AddSubscriptionAsync(PleskConnection connection,
        PleskNewSubscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var operation = new XElement(
            "webspace",
            new XElement(
                "add",
                new XElement(
                    "gen_setup",
                    new XElement("name", subscription.Domain),
                    new XElement("owner-login", subscription.OwnerLogin),
                    new XElement("htype", VirtualHostingType),
                    new XElement("ip_address", subscription.IpAddress)),
                new XElement(
                    "hosting",
                    new XElement(
                        VirtualHostingType,
                        Property("ftp_login", subscription.SystemUser),
                        Property("ftp_password", subscription.Password),
                        new XElement("ip_address", subscription.IpAddress))),
                new XElement("plan-name", subscription.PlanName)));
        var reply = await SendAsync(connection, operation, ct);
        return new PleskCommandResult(reply.IsSuccess, reply.ErrorCode);
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<string>> FindPlanGuidAsync(PleskConnection connection, string planName,
        CancellationToken ct)
    {
        var operation = new XElement(
            "service-plan",
            new XElement("get", new XElement("filter", new XElement("name", planName))));
        var reply = await SendAsync(connection, operation, ct);
        if (!reply.IsSuccess)
        {
            return reply.ErrorCode == PleskErrorCodes.ObjectNotFound ? PleskLookup<string>.NotFound
                : PleskLookup<string>.Unknown;
        }

        return reply.Result?.Element("guid")?.Value is { Length: > 0 } guid
            ? PleskLookup<string>.Found(guid)
            : PleskLookup<string>.Unknown;
    }

    /// <inheritdoc/>
    public async Task<bool> SwitchSubscriptionPlanAsync(PleskConnection connection, string ownerLogin, string planGuid,
        CancellationToken ct)
    {
        var operation = new XElement(
            "webspace",
            new XElement(
                "switch-subscription",
                new XElement("filter", new XElement("owner-login", ownerLogin)),
                new XElement("plan-guid", planGuid)));
        return (await SendAsync(connection, operation, ct)).IsSuccess;
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<string>> CreateSessionAsync(PleskConnection connection, string login, string userIp,
        CancellationToken ct)
    {
        // Plesk wants the address base64-encoded, and an empty source_server for a local session.
        var operation = new XElement(
            "server",
            new XElement(
                "create_session",
                new XElement("login", login),
                new XElement(
                    "data",
                    new XElement("user_ip", Convert.ToBase64String(Encoding.ASCII.GetBytes(userIp))),
                    new XElement("source_server", string.Empty))));
        var reply = await SendAsync(connection, operation, ct);
        return reply.Result?.Element("id")?.Value is { Length: > 0 } id
            ? PleskLookup<string>.Found(id)
            : PleskLookup<string>.Unknown;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Staff usually enter the public address, while a Plesk node behind NAT knows only its private one and refuses a
    /// subscription on any address it does not hold. The entered address is therefore used only when Plesk confirms it.
    /// </remarks>
    public async Task<PleskLookup<string>> FindHostingIpAsync(PleskConnection connection, string? preferred,
        CancellationToken ct)
    {
        var reply = await SendAsync(connection, new XElement("ip", new XElement("get")), ct);
        if (!reply.IsSuccess)
        {
            return PleskLookup<string>.Unknown;
        }

        var addresses = reply.Result?
            .Descendants()
            .Select(e => (Address: e.Element("ip_address")?.Value, Type: e.Element("type")?.Value))
            .Where(a => a.Address is not null)
            .ToList() ?? [];

        if (preferred is not null && addresses.Exists(a => string.Equals(a.Address, preferred,
            StringComparison.Ordinal)))
        {
            return PleskLookup<string>.Found(preferred);
        }

        var shared = addresses
            .Where(a => string.Equals(a.Type, SharedIpType, StringComparison.OrdinalIgnoreCase))
            .Select(a => a.Address)
            .FirstOrDefault();
        return shared is null ? PleskLookup<string>.NotFound : PleskLookup<string>.Found(shared);
    }

    /// <inheritdoc/>
    public async Task<bool> SetSystemUserPasswordAsync(PleskConnection connection, string ownerLogin, string password,
        CancellationToken ct)
    {
        var operation = new XElement(
            "webspace",
            new XElement(
                "set",
                new XElement("filter", new XElement("owner-login", ownerLogin)),
                new XElement(
                    "values",
                    new XElement("hosting", new XElement(VirtualHostingType, Property("ftp_password", password))))));
        return (await SendAsync(connection, operation, ct)).IsSuccess;
    }

    /// <summary>Builds a customer operation.</summary>
    /// <param name="verb">The verb, e.g. <c>get</c>.</param>
    /// <param name="content">The verb's children.</param>
    /// <returns>The operation.</returns>
    private static XElement Customer(string verb, params object[] content)
    {
        return new XElement("customer", new XElement(verb, content));
    }

    /// <summary>Builds a filter that selects one customer by login.</summary>
    /// <param name="login">The customer's login.</param>
    /// <returns>The filter.</returns>
    private static XElement ByLogin(string login)
    {
        return new XElement("filter", new XElement("login", login));
    }

    /// <summary>Builds a hosting property.</summary>
    /// <param name="name">The property name.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The property element.</returns>
    private static XElement Property(string name, string value)
    {
        return new XElement("property", new XElement("name", name), new XElement("value", value));
    }

    /// <summary>Names an operation for a log line, e.g. <c>customer.get</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The object and verb.</returns>
    private static string OperationName(XElement operation)
    {
        return $"{operation.Name}.{operation.Elements().FirstOrDefault()?.Name}";
    }

    /// <summary>Changes one customer setting.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="setting">The <c>gen_info</c> child to set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    private async Task<bool> SetCustomerAsync(PleskConnection connection, string login, XElement setting,
        CancellationToken ct)
    {
        var operation = Customer("set", ByLogin(login), new XElement("values", new XElement("gen_info", setting)));
        return (await SendAsync(connection, operation, ct)).IsSuccess;
    }

    /// <summary>Sends one operation and reads its reply.</summary>
    /// <param name="connection">The server to send it to.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reply; a refusal is a reply with its error code.</returns>
    /// <exception cref="PleskApiException">
    /// Plesk could not be reached, answered an HTTP error, answered more than the cap, or answered something that is
    /// not a Plesk reply.
    /// </exception>
    private async Task<PleskReply> SendAsync(PleskConnection connection, XElement operation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var name = OperationName(operation);
        var reply = PleskPacket.Parse(await ExchangeAsync(connection, operation, name, ct));
        if (reply is null)
        {
            _logger.LogWarning("Plesk {Operation} answered something that is not a Plesk reply.", name);
            throw PleskApiException.NotAReply();
        }

        if (!reply.IsSuccess)
        {
            _logger.LogWarning("Plesk {Operation} was refused with code {ErrorCode}.", name, reply.ErrorCode);
        }

        return reply;
    }

    /// <summary>Builds the request, sends it on a client from the host's transport and reads the reply body.</summary>
    /// <param name="connection">The server to send it to.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="name">The operation's name, for the log lines.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body of a successful reply.</returns>
    /// <exception cref="PleskApiException">
    /// The request could not be built, got no answer, was answered by another address or with an HTTP error status
    /// (logged here), did not deliver its body within the deadline, or was answered with more than
    /// <see cref="MaxResponseBytes"/>.
    /// </exception>
    /// <remarks>
    /// The packet and the header are built inside the try, so a value that cannot be written (the callers refuse
    /// control characters first) never escapes as a format error: the request simply does not leave. The key travels in
    /// a custom header, which an automatic redirect would carry to the new address. The client the transport creates
    /// for the server does not follow redirects, a 3xx answer is an error status here, and an answer that does not
    /// come from the server's own scheme, host and port is not read.
    /// </remarks>
    private async Task<string> ExchangeAsync(PleskConnection connection, XElement operation, string name,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{connection.BaseUrl}{AgentPath}")
            {
                Content = new StringContent(PleskPacket.Build(operation), Encoding.UTF8, XmlMediaType),
            };
            request.Headers.Add(KeyHeader, connection.ApiKey);

            // The host owns the connection pool behind the client, so it is used for this one operation and not
            // disposed. It is created for the server, so the operator's setting for a self signed certificate applies.
            var http = _transport.CreateClient(connection.Server);
            using var response = await _pluginHttp.SendAsync(http, request, HeadersTimeout, ct);
            PluginHttp.EnsureFinalHost(response, new Uri(connection.BaseUrl));
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Plesk {Operation} answered HTTP {StatusCode}.", name, (int)response.StatusCode);
                var refusedKey = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
                throw PleskApiException.Status((int)response.StatusCode, refusedKey);
            }

            var body = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, _bodyTimeout, ct);

            // UTF-8 whatever charset the response header names: the XML API's packets are UTF-8, a header that
            // disagrees would misread the bytes, and a byte order mark still wins.
            using var reader = new StreamReader(
                new MemoryStream(body),
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true);
            return await reader.ReadToEndAsync(ct);
        }
        catch (PluginHttpException fault)
        {
            // The kind of fault only: its text could name the address, which the host's guard may have refused.
            _logger.LogWarning("Plesk {Operation} failed ({Fault}).", name, fault.Fault);
            throw fault.Fault == PluginHttpFault.TooLarge
                ? PleskApiException.TooLarge()
                : PleskApiException.Unreachable();
        }
        catch (Exception ex) when (ex is not PleskApiException && !ct.IsCancellationRequested)
        {
            // The exception type only: its text could name the address or a value of the packet.
            _logger.LogWarning("Plesk {Operation} could not be sent ({ErrorType}).", name, ex.GetType().Name);
            throw PleskApiException.Unreachable();
        }
    }
}
