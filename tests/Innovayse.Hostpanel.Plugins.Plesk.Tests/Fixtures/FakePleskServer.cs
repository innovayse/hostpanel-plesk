using System.Net;
using System.Text;
using System.Xml.Linq;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// A stand-in for a whole Plesk server that remembers its customers and subscriptions, so the SDK's contract checks can
/// repeat an operation and see what a real server would answer the second time. It answers the packets the plugin sends
/// and nothing else; it is the HTTP boundary, not a copy of our own code.
/// </summary>
public sealed class FakePleskServer : RecordingHandler
{
    /// <summary>The key the server accepts.</summary>
    public const string ValidKey = "fake-server-key";

    /// <summary>The plan the server holds.</summary>
    public const string PlanName = "Unlimited";

    /// <summary>The customers the server holds, by login, with whether each is disabled.</summary>
    private readonly Dictionary<string, bool> _customers = [];

    /// <summary>The subscriptions the server holds, by owner login, with the domain.</summary>
    private readonly Dictionary<string, string> _subscriptions = [];

    /// <summary>Gets how many customers the server holds.</summary>
    public int CustomerCount => _customers.Count;

    /// <summary>Gets a value indicating whether the server holds a customer.</summary>
    /// <param name="login">The customer's login.</param>
    /// <returns><see langword="true"/> when the customer exists.</returns>
    public bool HasCustomer(string login)
    {
        return _customers.ContainsKey(login);
    }

    /// <summary>Tells whether a customer is disabled.</summary>
    /// <param name="login">The customer's login.</param>
    /// <returns><see langword="true"/> when the customer exists and is disabled.</returns>
    public bool IsDisabled(string login)
    {
        return _customers.TryGetValue(login, out var disabled) && disabled;
    }

    /// <inheritdoc/>
    protected override HttpResponseMessage Reply(string body)
    {
        var request = XElement.Parse(body);
        if (!string.Equals(Requests[^1].Key, ValidKey, StringComparison.Ordinal))
        {
            return Xml("<packet><system><status>error</status><errcode>11003</errcode>" +
                "<errtext>key is not found</errtext></system></packet>");
        }

        var operation = request.Elements().Single();
        return Xml(Handle(operation.Name.LocalName, operation.Elements().Single()));
    }

    /// <summary>Answers one operation.</summary>
    /// <param name="area">The object the operation is on, e.g. <c>customer</c>.</param>
    /// <param name="verb">The verb element with its children.</param>
    /// <returns>The reply packet.</returns>
    private string Handle(string area, XElement verb)
    {
        var key = area + "." + verb.Name.LocalName;
        var filter = verb.Element("filter");
        var login = filter?.Element("login")?.Value ?? filter?.Element("owner-login")?.Value;
        switch (key)
        {
            case "ip.get":
                return PleskReplies.IpList;
            case "server.get":
                return PleskReplies.ServerStat.Replace("<clients>42</clients>",
                    $"<clients>{_customers.Count}</clients>");
            case "service-plan.get":
                return filter?.Element("name")?.Value switch
                {
                    null => PleskReplies.PlanList,
                    PlanName => PleskReplies.PlanFound,
                    _ => PleskReplies.NoSuchPlan,
                };
            case "customer.add":
                return AddCustomer(verb.Element("gen_info")!.Element("login")!.Value);
            case "customer.get":
                return GetCustomer(login!);
            case "customer.set":
                return SetCustomer(login!, verb.Element("values")!.Element("gen_info")!);
            case "customer.del":
                return DeleteCustomer(login!);
            case "webspace.add":
                return AddSubscription(verb);
            case "webspace.get" when filter?.Element("owner-login") is null:
                return ListSubscriptions();
            case "webspace.get" when verb.Element("dataset")?.Element("disk_usage") is not null:
                return _subscriptions.ContainsKey(login!) ? PleskReplies.SubscriptionUsage : PleskReplies.NoSubscription;
            case "webspace.get":
                return GetSubscription(login!);
            case "webspace.get_traffic":
                return PleskReplies.NoTraffic;
            case "webspace.set":
            case "webspace.switch-subscription":
                return _subscriptions.ContainsKey(login!) ? PleskReplies.SubscriptionOk : PleskReplies.NoSuchCustomer;
            case "server.create_session":
                return _customers.ContainsKey(verb.Element("login")!.Value)
                    ? "<packet><server><create_session><result><status>ok</status><id>fake-session</id></result>" +
                        "</create_session></server></packet>"
                    : PleskReplies.NoSuchCustomer;
            default:
                throw new InvalidOperationException("The fake Plesk server does not know " + key);
        }
    }

    /// <summary>Adds a customer unless the login is taken.</summary>
    /// <param name="login">The login.</param>
    /// <returns>The reply packet.</returns>
    private string AddCustomer(string login)
    {
        if (!_customers.TryAdd(login, false))
        {
            return PleskReplies.AlreadyExists;
        }

        return PleskReplies.CustomerOk;
    }

    /// <summary>Reads a customer.</summary>
    /// <param name="login">The login.</param>
    /// <returns>The reply packet.</returns>
    private string GetCustomer(string login)
    {
        if (!_customers.TryGetValue(login, out var disabled))
        {
            return PleskReplies.NoSuchCustomer;
        }

        return PleskReplies.ActiveCustomer
            .Replace("testuser", login)
            .Replace("<status>0</status></gen_info>", $"<status>{(disabled ? 16 : 0)}</status></gen_info>");
    }

    /// <summary>Changes a customer's status or password.</summary>
    /// <param name="login">The login.</param>
    /// <param name="values">The <c>gen_info</c> element with the setting.</param>
    /// <returns>The reply packet.</returns>
    private string SetCustomer(string login, XElement values)
    {
        if (!_customers.ContainsKey(login))
        {
            return PleskReplies.NoSuchCustomer;
        }

        if (values.Element("status") is { } status)
        {
            _customers[login] = status.Value == "16";
        }

        return PleskReplies.CustomerOk;
    }

    /// <summary>Removes a customer with its subscription.</summary>
    /// <param name="login">The login.</param>
    /// <returns>The reply packet.</returns>
    private string DeleteCustomer(string login)
    {
        if (!_customers.Remove(login))
        {
            return PleskReplies.NoSuchCustomer;
        }

        _subscriptions.Remove(login);
        return PleskReplies.CustomerOk;
    }

    /// <summary>Adds a subscription for an existing customer on a known plan.</summary>
    /// <param name="verb">The <c>add</c> element.</param>
    /// <returns>The reply packet.</returns>
    private string AddSubscription(XElement verb)
    {
        var owner = verb.Element("gen_setup")!.Element("owner-login")!.Value;
        var domain = verb.Element("gen_setup")!.Element("name")!.Value;
        var plan = verb.Element("plan-name")!.Value;
        if (!_customers.ContainsKey(owner) || plan != PlanName || _subscriptions.ContainsKey(owner))
        {
            return PleskReplies.ProhibitedDomain;
        }

        _subscriptions[owner] = domain;
        return PleskReplies.SubscriptionOk;
    }

    /// <summary>Lists every subscription of the server, numbered in the order they were made.</summary>
    /// <returns>The reply packet.</returns>
    private string ListSubscriptions()
    {
        if (_subscriptions.Count == 0)
        {
            return PleskReplies.NoSubscriptionAtAll;
        }

        var results = _subscriptions.Select((s, index) =>
            $"<result><status>ok</status><id>{index + 1}</id><data><gen_info><name>{s.Value}</name><status>0</status>" +
            $"<owner-login>{s.Key}</owner-login></gen_info></data></result>");
        return $"<packet><webspace><get>{string.Concat(results)}</get></webspace></packet>";
    }

    /// <summary>Reads the subscription of an owner.</summary>
    /// <param name="owner">The owner's login.</param>
    /// <returns>The reply packet.</returns>
    private string GetSubscription(string owner)
    {
        if (!_customers.ContainsKey(owner))
        {
            return "<packet><webspace><get><result><status>error</status><errcode>1015</errcode>" +
                "<errtext>owner not found</errtext></result></get></webspace></packet>";
        }

        return _subscriptions.TryGetValue(owner, out var domain)
            ? PleskReplies.ExistingSubscription.Replace("example.com", domain)
            : PleskReplies.NoSubscription;
    }

    /// <summary>Wraps a packet in an HTTP reply.</summary>
    /// <param name="packet">The packet.</param>
    /// <returns>The reply.</returns>
    private static HttpResponseMessage Xml(string packet)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(packet, Encoding.UTF8, "text/xml"),
        };
    }
}
