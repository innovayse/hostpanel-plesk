namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The Plesk XML API error codes the plugin acts on.</summary>
/// <remarks>
/// Only these codes are read as an answer; every other refusal is reported as <c>Other</c>. The three are checked against
/// the code tables of the Plesk XML API documentation: 1007 is "inserted data already exists", 1013 is "object does not
/// exist" and 1015 is "object owner not found". The "absent" codes say an object does not exist. The documented meaning of
/// <see cref="NameRefused"/> is wider than a name that is taken: Plesk answers it for a prohibited domain name too (seen on
/// a Plesk 18 server), and nothing in the reply tells the two apart, so the plugin never trusts it for a customer and
/// always asks what the account looks like instead. That lookup is the rule, not a workaround, and it stays until Plesk
/// gives the two refusals different codes.
/// </remarks>
public static class PleskErrorCodes
{
    /// <summary>The object asked about does not exist.</summary>
    public const int ObjectNotFound = 1013;

    /// <summary>The owner a subscription was asked for does not exist.</summary>
    public const int OwnerNotFound = 1015;

    /// <summary>
    /// The name is refused: Plesk answers it for a subscription whose domain is already hosted and for one whose domain
    /// name is incorrect or prohibited. Both are a domain the panel will not take.
    /// </summary>
    public const int NameRefused = 1007;
}
