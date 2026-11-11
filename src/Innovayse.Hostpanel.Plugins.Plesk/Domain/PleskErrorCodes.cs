namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The Plesk XML API error codes the plugin acts on.</summary>
/// <remarks>
/// Only these codes are read as an answer; every other refusal is reported as <c>Other</c>, because the plugin has no live
/// Plesk server to verify more codes against. The "absent" codes say an object does not exist. Plesk reuses
/// <see cref="NameRefused"/> ("already exists") for other refusals too, a prohibited domain name among them, so the plugin
/// never trusts it for a customer and always asks what the account looks like instead.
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
