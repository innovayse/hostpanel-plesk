namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// The reply bodies a Plesk 18.0.82 server answered with, as the scripted stand-in sends them. Logins, domains
/// and keys are invented.
/// </summary>
public static class PleskReplies
{
    /// <summary>A customer add, set or del that succeeded.</summary>
    public const string CustomerOk =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><customer><add><result>""" +
            """<status>ok</status><id>2</id></result></add></customer></packet>""";

    /// <summary>A refusal whose text names the account and must never be repeated.</summary>
    public const string AlreadyExists =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><customer><add><result>""" +
            """<status>error</status><errcode>1007</errcode>""" +
            """<errtext>User account testuser already exists.</errtext></result></add></customer></packet>""";

    /// <summary>A webspace refusal Plesk raises with the same "exists" code for a prohibited domain.</summary>
    public const string ProhibitedDomain =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><add><result>""" +
            """<status>error</status><errcode>1007</errcode><errtext>Incorrect name example.com.</errtext>""" +
            """</result></add></webspace></packet>""";

    /// <summary>A webspace refusal with the code Plesk gives a plan it does not hold.</summary>
    public const string SubscriptionPlanRefused =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><add><result>""" +
            """<status>error</status><errcode>1013</errcode>""" +
            """<errtext>Service plan Nope does not exist.</errtext></result></add></webspace></packet>""";

    /// <summary>A webspace refusal with a code the plugin does not explain.</summary>
    public const string SubscriptionOtherRefused =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><add><result>""" +
            """<status>error</status><errcode>2204</errcode><errtext>Something about example.com.</errtext>""" +
            """</result></add></webspace></packet>""";

    /// <summary>A webspace add that succeeded.</summary>
    public const string SubscriptionOk =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><add><result>""" +
            """<status>ok</status><id>1</id></result></add></webspace></packet>""";

    /// <summary>An active customer; its <c>gen_info</c> status is the account's, not the call's.</summary>
    public const string ActiveCustomer =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><customer><get><result>""" +
            """<status>ok</status><id>2</id><data><gen_info><login>testuser</login><status>0</status>""" +
            """</gen_info></data></result></get></customer></packet>""";

    /// <summary>A customer disabled by the administrator.</summary>
    public const string SuspendedCustomer =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><customer><get><result>""" +
            """<status>ok</status><id>2</id><data><gen_info><login>testuser</login><status>16</status>""" +
            """</gen_info></data></result></get></customer></packet>""";

    /// <summary>Plesk's answer for a customer that does not exist.</summary>
    public const string NoSuchCustomer =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><customer><get><result>""" +
            """<status>error</status><errcode>1013</errcode><errtext>client does not exist</errtext></result>""" +
            """</get></customer></packet>""";

    /// <summary>The customer's subscription.</summary>
    public const string ExistingSubscription =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get><result>""" +
            """<status>ok</status><id>1</id><data><gen_info><name>example.com</name><status>0</status>""" +
            """</gen_info></data></result></get></webspace></packet>""";

    /// <summary>Every subscription of a server: three of them, the middle one disabled, in no particular order.</summary>
    public const string SubscriptionList =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get>""" +
            """<result><status>ok</status><id>9</id><data><gen_info><name>third.example.com</name><status>0</status>""" +
            """<owner-login>third</owner-login></gen_info></data></result>""" +
            """<result><status>ok</status><id>2</id><data><gen_info><name>first.example.com</name><status>0</status>""" +
            """<owner-login>first</owner-login></gen_info></data></result>""" +
            """<result><status>ok</status><id>5</id><data><gen_info><name>second.example.com</name>""" +
            """<status>16</status><owner-login>second</owner-login></gen_info></data></result>""" +
            """</get></webspace></packet>""";

    /// <summary>A server with no subscription at all, answered like an owner with none.</summary>
    public const string NoSubscriptionAtAll =
        """<packet><webspace><get><result><status>ok</status></result></get></webspace></packet>""";

    /// <summary>A customer that owns two subscriptions; the one made first has the lower id and comes second.</summary>
    public const string TwoSubscriptions =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get>""" +
            """<result><status>ok</status><id>8</id><data><gen_info><name>later.example.com</name><status>0</status>""" +
            """</gen_info></data></result>""" +
            """<result><status>ok</status><id>3</id><data><gen_info><name>first.example.com</name><status>0</status>""" +
            """</gen_info></data></result></get></webspace></packet>""";

    /// <summary>The disk and the limits of a subscription: 3 + 4 bytes in use, 1000 of disk, unlimited traffic.</summary>
    public const string SubscriptionUsage =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get><result>""" +
            """<status>ok</status><id>3</id><data><disk_usage><httpdocs>3</httpdocs><logs>4</logs></disk_usage>""" +
            """<limits><limit><name>disk_space</name><value>1000</value></limit>""" +
            """<limit><name>max_traffic</name><value>-1</value></limit></limits></data></result></get></webspace>""" +
            """</packet>""";

    /// <summary>The disk and limits of a subscription that has a traffic quota and no disk quota.</summary>
    public const string SubscriptionUsageWithTrafficQuota =
        """<packet><webspace><get><result><status>ok</status><id>3</id><data>""" +
            """<limits><limit><name>max_traffic</name><value>5000</value></limit></limits></data></result></get>""" +
            """</webspace></packet>""";

    /// <summary>The traffic of two days: 1 + 2 + 3 + 4 bytes on the first and 10 on the second.</summary>
    public const string SubscriptionTraffic =
        """<packet><webspace><get_traffic><result><status>ok</status><id>3</id>""" +
            """<traffic><date>2026-11-01</date><http_in>1</http_in><http_out>2</http_out><ftp_in>3</ftp_in>""" +
            """<ftp_out>4</ftp_out></traffic><traffic><date>2026-11-02</date><http_in>10</http_in></traffic>""" +
            """</result></get_traffic></webspace></packet>""";

    /// <summary>A traffic reply for a subscription that moved no bytes.</summary>
    public const string NoTraffic =
        """<packet><webspace><get_traffic><result><status>ok</status><id>3</id></result></get_traffic></webspace>""" +
            """</packet>""";

    /// <summary>Plesk's answer for a customer that owns no subscription.</summary>
    public const string NoSubscription =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get><result>""" +
            """<status>ok</status><filter-id>testuser</filter-id></result></get></webspace></packet>""";

    /// <summary>A service plan found by name.</summary>
    public const string PlanFound =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><service-plan><get><result>""" +
            """<status>ok</status><id>4</id><name>Unlimited</name><guid>plan-guid-4</guid></result></get>""" +
            """</service-plan></packet>""";

    /// <summary>
    /// Every service plan of a server: one with every quota, one with unlimited quotas and a limit that is not a
    /// number, and one with no limits at all.
    /// </summary>
    public const string PlanList =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><service-plan><get>""" +
            """<result><status>ok</status><id>1</id><name>Basic</name><guid>g1</guid>""" +
            """<limits><overuse>block</overuse>""" +
            """<limit><name>disk_space</name><value>1073741824</value></limit>""" +
            """<limit><name>max_traffic</name><value>5368709120</value></limit>""" +
            """<limit><name>max_box</name><value>5</value></limit>""" +
            """<limit><name>max_db</name><value>2</value></limit>""" +
            """<limit><name>max_site</name><value>1</value></limit></limits></result>""" +
            """<result><status>ok</status><id>2</id><name>Unlimited</name><guid>g2</guid><limits>""" +
            """<limit><name>disk_space</name><value>-1</value></limit>""" +
            """<limit><name>max_box</name><value>-1</value></limit>""" +
            """<limit><name>max_db</name><value>many</value></limit></limits></result>""" +
            """<result><status>ok</status><id>3</id><name>Bare</name><guid>g3</guid></result>""" +
            """</get></service-plan></packet>""";

    /// <summary>A server that holds no service plan, answered like a server with no subscription.</summary>
    public const string NoPlans =
        """<packet><service-plan><get><result><status>ok</status></result></get></service-plan></packet>""";

    /// <summary>The disk and every quota of a subscription, including those that count things.</summary>
    public const string SubscriptionUsageWithCounts =
        """<packet><webspace><get><result><status>ok</status><id>3</id><data><disk_usage><httpdocs>3</httpdocs>""" +
            """</disk_usage><limits><limit><name>max_box</name><value>10</value></limit>""" +
            """<limit><name>max_db</name><value>-1</value></limit><limit><name>max_site</name><value>4</value>""" +
            """</limit></limits></data></result></get></webspace></packet>""";

    /// <summary>Plesk's answer for a service plan it does not have.</summary>
    public const string NoSuchPlan =
        """<packet><service-plan><get><result><status>error</status><errcode>1013</errcode>""" +
            """<errtext>There is no such a service plan</errtext></result></get></service-plan></packet>""";

    /// <summary>A refusal raised before any operation is read, with a code the plugin does not explain.</summary>
    public const string OtherRefusal =
        """<?xml version="1.0"?><packet version="1.6.9.1"><system><status>error</status><errcode>2204</errcode>""" +
            """<errtext>something is wrong</errtext></system></packet>""";

    /// <summary>A refusal raised before any operation is read because the key's owner has no permission for it.</summary>
    public const string PermissionDenied =
        """<?xml version="1.0"?><packet version="1.6.9.1"><system><status>error</status><errcode>1006</errcode>""" +
            """<errtext>Permission denied</errtext></system></packet>""";

    /// <summary>A refusal raised before any operation is read because the key is wrong.</summary>
    public const string WrongKey =
        """<?xml version="1.0"?><packet version="1.6.9.1"><system><status>error</status><errcode>11003</errcode>""" +
            """<errtext>key is not found</errtext></system></packet>""";

    /// <summary>The server's addresses as Plesk lists them: a private exclusive one and a private shared one.</summary>
    public const string IpList =
        """<packet><ip><get><result><status>ok</status><addresses><ip_info><ip_address>10.0.0.5</ip_address>""" +
            """<type>exclusive</type></ip_info><ip_info><ip_address>10.0.0.6</ip_address><type>shared</type>""" +
            """</ip_info></addresses></result></get></ip></packet>""";

    /// <summary>The addresses of a Plesk node that lists none at all.</summary>
    public const string NoAddresses =
        "<packet><ip><get><result><status>ok</status>" +
        "<addresses/></result></get></ip></packet>";

    /// <summary>The server statistics a connection test reads.</summary>
    public const string ServerStat =
        """<packet><server><get><result><status>ok</status><stat><objects><clients>42</clients></objects><version>""" +
            """<plesk_version>18.0.82</plesk_version></version></stat></result></get></server></packet>""";

    /// <summary>A session Plesk opened for a customer.</summary>
    public const string SessionOpened =
        """<packet><server><create_session><result><status>ok</status><id>abc</id></result></create_session>""" +
            """</server></packet>""";

    /// <summary>A body that is not a Plesk reply at all.</summary>
    public const string BadGateway = "<html>Bad Gateway</html>";
}
