using System.Globalization;
using System.Text;
using System.Xml.Linq;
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
    /// The most bytes of one reply the client buffers. A Plesk reply is a few kilobytes and a full listing a few
    /// megabytes; anything past this is a misbehaving or hostile endpoint, and it is refused instead of being held in
    /// memory.
    /// </summary>
    public const long MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>How many bytes of a reply are read at a time.</summary>
    private const int ChunkBytes = 81920;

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

    /// <summary>Initializes a new instance of the <see cref="PleskApiClient"/> class.</summary>
    /// <param name="transport">The host's door to the network: every request is sent on a client it creates.</param>
    /// <param name="logger">Records failed calls without the panel's own text.</param>
    public PleskApiClient(IPanelTransport transport, ILogger logger)
    {
        _transport = transport;
        _logger = logger;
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
    /// <exception cref="PleskApiException">Plesk could not be reached, answered an HTTP error, or answered something
    /// that is not a Plesk reply.</exception>
    private async Task<PleskReply> SendAsync(PleskConnection connection, XElement operation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var name = OperationName(operation);
        var (isSuccess, status, body) = await ExchangeAsync(connection, operation, name, ct);
        if (!isSuccess)
        {
            _logger.LogWarning("Plesk {Operation} answered HTTP {StatusCode}.", name, status);
            throw PleskApiException.Status(status);
        }

        var reply = PleskPacket.Parse(body);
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

    /// <summary>
    /// Reads a reply body as text, refusing one longer than <see cref="MaxResponseBytes"/>. The response is read as a
    /// stream (the request asks for the headers first), so a body past the cap is stopped while it arrives, not after
    /// it is held.
    /// </summary>
    /// <param name="content">The reply's content.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body, decoded as UTF-8 unless a byte order mark says otherwise.</returns>
    /// <exception cref="PleskApiException">The body is longer than the cap, by its declared length or while it is
    /// read.</exception>
    private static async Task<string> ReadBoundedAsync(HttpContent content, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            throw PleskApiException.TooLarge();
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw PleskApiException.TooLarge();
            }

            buffer.Write(chunk, 0, read);
        }

        // UTF-8 whatever charset the response header names: the XML API's packets are UTF-8, a header that disagrees
        // would misread the bytes, and a byte order mark still wins.
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct);
    }

    /// <summary>Builds the request and sends it on a client from the host's transport, then reads the status and the
    /// body.</summary>
    /// <param name="connection">The server to send it to.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="name">The operation's name, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Whether the HTTP status is a success (the range <see cref="HttpResponseMessage.IsSuccessStatusCode"/> defines,
    /// so the caller does not repeat it), the status itself, which the log line and
    /// <see cref="PleskApiException.Status"/> need, and the body when the status is a success.
    /// </returns>
    /// <exception cref="PleskApiException">The request could not be built, got no answer, or was answered with more
    /// than <see cref="MaxResponseBytes"/> (<see cref="PleskApiException.TooLarge"/>).</exception>
    /// <remarks>
    /// The packet and the header are built inside the try, so a value that cannot be written (the callers refuse
    /// control characters first) never escapes as a format error: the request simply does not leave. The key travels in
    /// a custom header, which an automatic redirect would carry to the new address. The plugin cannot turn redirects
    /// off on a client it does not build, so the host must create the clients of this transport without them; a 3xx
    /// answer that does reach the plugin is an error status here and is never followed.
    /// </remarks>
    private async Task<(bool IsSuccess, int Status, string Body)> ExchangeAsync(PleskConnection connection,
        XElement operation, string name, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{connection.BaseUrl}{AgentPath}")
            {
                Content = new StringContent(PleskPacket.Build(operation), Encoding.UTF8, XmlMediaType),
            };
            request.Headers.Add(KeyHeader, connection.ApiKey);

            // The host owns the connection pool behind the client, so it is used for this one operation and not
            // disposed.
            var http = _transport.CreateClient();
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                return (false, (int)response.StatusCode, string.Empty);
            }

            return (true, (int)response.StatusCode, await ReadBoundedAsync(response.Content, ct));
        }
        catch (Exception ex) when (ex is not PleskApiException && !ct.IsCancellationRequested)
        {
            // The exception type only: its text could name the address, which the host's guard may have refused.
            _logger.LogWarning("Plesk {Operation} could not be sent ({ErrorType}).", name, ex.GetType().Name);
            throw PleskApiException.Unreachable();
        }
    }
}
