namespace Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

/// <summary>
/// The customer status values the Plesk XML API uses in <c>gen_info</c>; the numbers are Plesk's
/// own.
/// </summary>
public enum PleskCustomerStatus
{
    /// <summary>The customer is active.</summary>
    Active = 0,

    /// <summary>The customer is disabled by the administrator, which also disables its subscriptions.</summary>
    DisabledByAdmin = 16,
}
