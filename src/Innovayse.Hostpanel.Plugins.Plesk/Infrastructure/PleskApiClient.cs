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
/// outcome is then unknown, and a failed read must never convince a caller that an account is gone. A key Plesk refuses,
/// by HTTP 401 or 403 or by one of the access error codes, throws it too, marked
/// <see cref="PleskApiException.IsAuthenticationRefusal"/>, and the entry point answers that as an access refusal for
/// every operation, in one place.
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
    /// The most bytes of the reply to the subscription listing and to the plan listing, 16 MiB. The reply holds one
    /// entry for every subscription (a few hundred bytes each) or every service plan (a few kilobytes each) of the
    /// server, so it grows with the server and the ordinary cap would make a large server impossible to list. It stays
    /// bounded all the same: a server that answers more is refused.
    /// </summary>
    public const int MaxListingResponseBytes = 16 * 1024 * 1024;

    /// <summary>The element a subscription's owner login travels in, in a filter and in the reply.</summary>
    private const string OwnerLoginElement = "owner-login";

    /// <summary>The element that names the object a Plesk reply is about.</summary>
    private const string IdElement = "id";

    /// <summary>The limit that caps the disk space of a subscription, in bytes.</summary>
    private const string DiskSpaceLimit = "disk_space";

    /// <summary>The limit that caps the traffic of a subscription in a month, in bytes.</summary>
    private const string TrafficLimit = "max_traffic";

    /// <summary>The limit that caps the mailboxes of a subscription.</summary>
    private const string MailboxesLimit = "max_box";

    /// <summary>The limit that caps the databases of a subscription.</summary>
    private const string DatabasesLimit = "max_db";

    /// <summary>The limit that caps the domains (sites) of a subscription.</summary>
    private const string SitesLimit = "max_site";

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

    /// <summary>The address type Plesk gives an IP reserved for one subscription.</summary>
    private const string ExclusiveIpType = "exclusive";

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
    public async Task<bool> AddCustomerAsync(PleskConnection connection, PleskNewCustomer customer,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(customer);

        // The order is the schema's: personal name, login, password, then the e-mail address.
        var info = new XElement(
            "gen_info",
            new XElement("pname", customer.DisplayName),
            new XElement("login", customer.Login),
            new XElement("passwd", customer.Password));
        if (customer.Email is not null)
        {
            info.Add(new XElement("email", customer.Email));
        }

        return (await SendAsync(connection, Customer("add", info), ct)).IsSuccess;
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

        if (ReadSubscriptions(reply) is not { } subscriptions)
        {
            return PleskLookup<PleskSubscription>.Unknown;
        }

        // A customer with no subscription is answered "ok" with no id at all.
        if (subscriptions.Count == 0)
        {
            return PleskLookup<PleskSubscription>.NotFound;
        }

        // The one the service was made with is the oldest of the owner's subscriptions, the lowest id.
        var (id, result) = subscriptions.OrderBy(s => s.Id).First();
        return result.Element("data")?.Element("gen_info")?.Element("name")?.Value is { } domain
            ? PleskLookup<PleskSubscription>.Found(new PleskSubscription(id, domain))
            : PleskLookup<PleskSubscription>.Unknown;
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<PleskAccountPage>> ListSubscriptionsAsync(PleskConnection connection, int afterId,
        int pageSize, CancellationToken ct)
    {
        // An empty filter selects every subscription the key may see. Plesk cannot page the answer, so each page reads
        // it whole, within the listing cap, and cuts the page by id, which stays right when subscriptions come and go
        // between two pages.
        var operation = new XElement(
            "webspace",
            new XElement("get", new XElement("filter"), new XElement("dataset", new XElement("gen_info"))));
        var reply = await SendAsync(connection, operation, ct, MaxListingResponseBytes);
        if (!reply.IsSuccess || ReadSubscriptions(reply) is not { } subscriptions)
        {
            return PleskLookup<PleskAccountPage>.Unknown;
        }

        var listed = new List<PleskListedAccount>();
        foreach (var (id, result) in subscriptions.Where(s => s.Id > afterId).OrderBy(s => s.Id).Take(pageSize + 1))
        {
            var info = result.Element("data")?.Element("gen_info");
            if (info?.Element("name")?.Value is not { } domain
                || info.Element(OwnerLoginElement)?.Value is not { } owner
                || !int.TryParse(info.Element("status")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var status))
            {
                return PleskLookup<PleskAccountPage>.Unknown;
            }

            listed.Add(new PleskListedAccount(id, owner, domain, status != (int)PleskCustomerStatus.Active));
        }

        return PleskLookup<PleskAccountPage>.Found(new PleskAccountPage(listed.Take(pageSize).ToList(),
            listed.Count > pageSize));
    }

    /// <inheritdoc/>
    public async Task<PleskLookup<PleskUsage>> FindUsageAsync(PleskConnection connection, string ownerLogin,
        DateOnly trafficSince, CancellationToken ct)
    {
        var operation = new XElement(
            "webspace",
            new XElement(
                "get",
                new XElement("filter", new XElement(OwnerLoginElement, ownerLogin)),
                new XElement("dataset", new XElement("disk_usage"), new XElement("limits"))));
        var reply = await SendAsync(connection, operation, ct);
        if (!reply.IsSuccess)
        {
            return reply.ErrorCode is PleskErrorCodes.ObjectNotFound or PleskErrorCodes.OwnerNotFound
                ? PleskLookup<PleskUsage>.NotFound
                : PleskLookup<PleskUsage>.Unknown;
        }

        if (ReadSubscriptions(reply) is not { } subscriptions)
        {
            return PleskLookup<PleskUsage>.Unknown;
        }

        if (subscriptions.Count == 0)
        {
            return PleskLookup<PleskUsage>.NotFound;
        }

        var (id, result) = subscriptions.OrderBy(s => s.Id).First();
        var data = result.Element("data");
        var traffic = await ReadTrafficAsync(connection, id, trafficSince, ct);
        return traffic is not { } used
            ? PleskLookup<PleskUsage>.Unknown
            : PleskLookup<PleskUsage>.Found(new PleskUsage(
                ReadDiskUsed(data?.Element("disk_usage")),
                used,
                ReadLimits(data?.Element("limits"))));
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
    public async Task<PleskLookup<IReadOnlyList<PleskPlan>>> ListPlansAsync(PleskConnection connection,
        CancellationToken ct)
    {
        // An empty filter selects every plan of the key's owner. The limits come with the plan: the operation cannot
        // be asked for a group of settings.
        var operation = new XElement("service-plan", new XElement("get", new XElement("filter")));
        var reply = await SendAsync(connection, operation, ct, MaxListingResponseBytes);
        if (!reply.IsSuccess)
        {
            return PleskLookup<IReadOnlyList<PleskPlan>>.Unknown;
        }

        // A server with no plan is answered "ok" with a result that names none.
        var plans = reply.Results
            .Where(r => r.Element("name") is not null)
            .Select(r => new PleskPlan(r.Element("name")!.Value, ReadLimits(r.Element("limits"))))
            .ToList();
        return PleskLookup<IReadOnlyList<PleskPlan>>.Found(plans);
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

        var addresses = reply.Results.SelectMany(r => r.Descendants())
            .Select(ReadAddress)
            .OfType<PleskAddress>()
            .ToList();

        return PleskHostingAddresses.Choose(preferred, addresses) is { } chosen
            ? PleskLookup<string>.Found(chosen)
            : PleskLookup<string>.NotFound;
    }

    /// <summary>Reads an address from one element of the address list.</summary>
    /// <param name="element">An element of the <c>ip</c> reply.</param>
    /// <returns>The address; null for an element that is not one the plugin acts on.</returns>
    private static PleskAddress? ReadAddress(XElement element)
    {
        return element.Element("ip_address")?.Value is { } address
            && ReadAddressType(element.Element("type")?.Value) is { } type
            ? new PleskAddress(address, type)
            : null;
    }

    /// <summary>Reads the type of an address as Plesk writes it.</summary>
    /// <param name="text">The text of the <c>type</c> element.</param>
    /// <returns>The type, or null for one the plugin does not act on.</returns>
    private static PleskAddressType? ReadAddressType(string? text)
    {
        if (string.Equals(text, SharedIpType, StringComparison.OrdinalIgnoreCase))
        {
            return PleskAddressType.Shared;
        }

        return string.Equals(text, ExclusiveIpType, StringComparison.OrdinalIgnoreCase)
            ? PleskAddressType.Exclusive
            : null;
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

    /// <summary>Reads the subscriptions a <c>webspace.get</c> reply is about.</summary>
    /// <param name="reply">The successful reply.</param>
    /// <returns>
    /// Each subscription's id with its result; none when the reply carries no id, which is how Plesk answers an owner
    /// with no subscription; null when an id is not a number.
    /// </returns>
    private static List<(int Id, XElement Result)>? ReadSubscriptions(PleskReply reply)
    {
        var subscriptions = new List<(int Id, XElement Result)>();
        foreach (var result in reply.Results)
        {
            if (result.Element(IdElement)?.Value is not { } idText)
            {
                continue;
            }

            if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                return null;
            }

            subscriptions.Add((id, result));
        }

        return subscriptions;
    }

    /// <summary>Adds up the disk usage Plesk itemises.</summary>
    /// <param name="usage">The <c>disk_usage</c> element, or null when the reply has none.</param>
    /// <returns>The total in bytes; null when Plesk reports none.</returns>
    private static long? ReadDiskUsed(XElement? usage)
    {
        var parts = (usage?.Elements() ?? []).Select(e => ReadBytes(e.Value)).OfType<long>().ToList();
        return parts.Count == 0 ? null : parts.Sum();
    }

    /// <summary>Reads the limits the plugin reports.</summary>
    /// <param name="limits">The <c>limits</c> element, or null when the reply has none.</param>
    /// <returns>The limits; each one is null when there is none, it is unlimited or it is unreadable.</returns>
    private static PleskLimits ReadLimits(XElement? limits)
    {
        return new PleskLimits(
            ReadLimit(limits, DiskSpaceLimit),
            ReadLimit(limits, TrafficLimit),
            ReadCount(limits, MailboxesLimit),
            ReadCount(limits, DatabasesLimit),
            ReadCount(limits, SitesLimit));
    }

    /// <summary>Reads one resource limit that counts things.</summary>
    /// <param name="limits">The <c>limits</c> element, or null when the reply has none.</param>
    /// <param name="name">The limit's name.</param>
    /// <returns>
    /// The limit; null when there is none, it is unlimited (a negative value), unreadable or too large.
    /// </returns>
    private static int? ReadCount(XElement? limits, string name)
    {
        return ReadLimit(limits, name) is { } count and <= int.MaxValue ? (int)count : null;
    }

    /// <summary>Reads one resource limit.</summary>
    /// <param name="limits">The <c>limits</c> element, or null when the reply has none.</param>
    /// <param name="name">The limit's name.</param>
    /// <returns>
    /// The limit, in bytes for a size and in units for a count; null when there is none, it is unlimited (a negative
    /// value) or unreadable.
    /// </returns>
    private static long? ReadLimit(XElement? limits, string name)
    {
        var limit = limits?.Elements("limit").FirstOrDefault(l => l.Element("name")?.Value == name);
        return limit?.Element("value")?.Value is { } text && ReadBytes(text) is { } bytes ? bytes : null;
    }

    /// <summary>Reads a non negative whole figure of Plesk, a size in bytes or a count.</summary>
    /// <param name="text">The element text.</param>
    /// <returns>The figure; null when it is not a number or is negative, which Plesk writes for "unlimited".</returns>
    private static long? ReadBytes(string text)
    {
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) && bytes >= 0
            ? bytes
            : null;
    }

    /// <summary>Adds up the traffic of a subscription since a day.</summary>
    /// <param name="connection">The server the subscription is on.</param>
    /// <param name="subscriptionId">The subscription's id.</param>
    /// <param name="since">The first day counted; the last is today.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The bytes sent and received over every service; null when Plesk refused.</returns>
    private async Task<long?> ReadTrafficAsync(PleskConnection connection, int subscriptionId, DateOnly since,
        CancellationToken ct)
    {
        var operation = new XElement(
            "webspace",
            new XElement(
                "get_traffic",
                new XElement("filter", new XElement(IdElement, subscriptionId)),
                new XElement("since_date", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))));
        var reply = await SendAsync(connection, operation, ct);
        if (!reply.IsSuccess)
        {
            return null;
        }

        // One entry for each day, with the date and then a figure for each direction of each service.
        return reply.Results
            .SelectMany(r => r.Elements("traffic"))
            .SelectMany(day => day.Elements().Where(e => e.Name != "date"))
            .Sum(e => ReadBytes(e.Value) ?? 0);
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
    /// <param name="maxResponseBytes">The most bytes of the reply the client buffers; a listing is allowed more than the
    /// other operations.</param>
    /// <returns>The reply; a refusal is a reply with its error code.</returns>
    /// <exception cref="PleskApiException">
    /// Plesk could not be reached, answered an HTTP error, answered more than the cap, answered something that is
    /// not a Plesk reply, or refused the key with one of the access error codes.
    /// </exception>
    private async Task<PleskReply> SendAsync(PleskConnection connection, XElement operation, CancellationToken ct,
        int maxResponseBytes = MaxResponseBytes)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var name = OperationName(operation);
        var reply = PleskPacket.Parse(await ExchangeAsync(connection, operation, name, maxResponseBytes, ct));
        if (reply is null)
        {
            _logger.LogWarning("Plesk {Operation} answered something that is not a Plesk reply.", name);
            throw PleskApiException.NotAReply();
        }

        if (!reply.IsSuccess)
        {
            _logger.LogWarning("Plesk {Operation} was refused with code {ErrorCode}.", name, reply.ErrorCode);
            if (PleskErrorCodes.IsAccessRefusal(reply.ErrorCode))
            {
                throw PleskApiException.KeyRefused();
            }
        }

        return reply;
    }

    /// <summary>Builds the request, sends it on a client from the host's transport and reads the reply body.</summary>
    /// <param name="connection">The server to send it to.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="name">The operation's name, for the log lines.</param>
    /// <param name="maxResponseBytes">The most bytes of the reply the client buffers.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body of a successful reply.</returns>
    /// <exception cref="PleskApiException">
    /// The request could not be built, got no answer, was answered by another address or with an HTTP error status
    /// (logged here), did not deliver its body within the deadline, or was answered with more than
    /// <paramref name="maxResponseBytes"/>.
    /// </exception>
    /// <remarks>
    /// The packet and the header are built inside the try, so a value that cannot be written (the callers refuse
    /// control characters first) never escapes as a format error: the request simply does not leave. The key travels in
    /// a custom header, which an automatic redirect would carry to the new address. The client the transport creates
    /// for the server does not follow redirects, a 3xx answer is an error status here, and an answer that does not
    /// come from the server's own scheme, host and port is not read.
    /// </remarks>
    private async Task<string> ExchangeAsync(PleskConnection connection, XElement operation, string name,
        int maxResponseBytes, CancellationToken ct)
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

            var body = await _pluginHttp.ReadBoundedAsync(response, maxResponseBytes, _bodyTimeout, ct);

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
