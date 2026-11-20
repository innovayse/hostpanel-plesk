namespace Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

/// <summary>The kinds of address Plesk lists for a server; the plugin acts on these two only.</summary>
public enum PleskAddressType
{
    /// <summary>An address every subscription of the server may share.</summary>
    Shared = 1,

    /// <summary>An address reserved for one subscription, which the plugin never picks on its own.</summary>
    Exclusive = 2,
}
