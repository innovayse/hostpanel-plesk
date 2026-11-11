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

    /// <summary>Plesk's answer for a customer that owns no subscription.</summary>
    public const string NoSubscription =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><webspace><get><result>""" +
            """<status>ok</status><filter-id>testuser</filter-id></result></get></webspace></packet>""";

    /// <summary>A service plan found by name.</summary>
    public const string PlanFound =
        """<?xml version="1.0" encoding="UTF-8"?><packet version="1.6.9.1"><service-plan><get><result>""" +
            """<status>ok</status><id>4</id><name>Unlimited</name><guid>plan-guid-4</guid></result></get>""" +
            """</service-plan></packet>""";

    /// <summary>Plesk's answer for a service plan it does not have.</summary>
    public const string NoSuchPlan =
        """<packet><service-plan><get><result><status>error</status><errcode>1013</errcode>""" +
            """<errtext>There is no such a service plan</errtext></result></get></service-plan></packet>""";

    /// <summary>A refusal raised before any operation is read, e.g. a wrong key.</summary>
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
