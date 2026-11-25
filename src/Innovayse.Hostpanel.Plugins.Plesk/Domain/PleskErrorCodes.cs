namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The Plesk XML API error codes the plugin acts on.</summary>
/// <remarks>
/// Only these codes are read as an answer; every other refusal is reported as <c>Other</c>. They are checked against
/// the code tables of the Plesk XML API documentation: 1007 is "inserted data already exists", 1013 is "object does not
/// exist" and 1015 is "object owner not found". The access codes (see <see cref="IsAccessRefusal"/>) are listed in the
/// reduced list of error codes of the same documentation. The "absent" codes say an object does not exist. The documented meaning of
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

    /// <summary>The authentication failed: the key is wrong.</summary>
    public const int AuthenticationFailed = 1001;

    /// <summary>The key's owner has no permission for the operation.</summary>
    public const int PermissionDenied = 1006;

    /// <summary>The key's owner may not use the panel.</summary>
    public const int PanelAccessDenied = 1010;

    /// <summary>The key's owner account is disabled.</summary>
    public const int AccountDisabled = 1011;

    /// <summary>The key's owner login is locked.</summary>
    public const int LoginLocked = 1012;

    /// <summary>The authentication method is unknown.</summary>
    public const int UnknownAuthenticationMethod = 1029;

    /// <summary>The secret key did not validate.</summary>
    public const int SecretKeyInvalid = 11003;

    /// <summary>
    /// Tells whether a refusal says the saved key may not do what was asked: a wrong key, a key without the permission, or
    /// a key whose owner is disabled or locked. Such a refusal is the same for every operation, so it is read in one place.
    /// </summary>
    /// <param name="errorCode">The error code of the refusal; null when the reply carried none.</param>
    /// <returns><see langword="true"/> when the code is one of the access codes.</returns>
    public static bool IsAccessRefusal(int? errorCode)
    {
        return errorCode is AuthenticationFailed or PermissionDenied or PanelAccessDenied or AccountDisabled
            or LoginLocked or UnknownAuthenticationMethod or SecretKeyInvalid;
    }
}
