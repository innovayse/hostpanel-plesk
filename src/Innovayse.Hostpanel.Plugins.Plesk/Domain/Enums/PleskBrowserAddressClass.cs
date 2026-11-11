namespace Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

/// <summary>What kind of address the browser that will open a single sign-on link has.</summary>
public enum PleskBrowserAddressClass
{
    /// <summary>A routable address; the session can be bound to it.</summary>
    Public = 1,

    /// <summary>A private address: legitimate on a private network, but also what a proxy that was not trusted looks like.</summary>
    Private = 2,

    /// <summary>Not an address, loopback or unspecified: never a browser, so no session can be bound to it.</summary>
    Unusable = 3,
}
