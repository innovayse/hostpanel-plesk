namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The resource limits Plesk reports for a service plan or a subscription. A limit that is absent or unlimited (Plesk
/// writes a negative value) is null.
/// </summary>
/// <param name="DiskBytes">The disk quota in bytes.</param>
/// <param name="TrafficBytes">The traffic quota of a month in bytes.</param>
/// <param name="Mailboxes">The number of mailboxes allowed.</param>
/// <param name="Databases">The number of databases allowed.</param>
/// <param name="Sites">The number of domains (sites) allowed.</param>
public sealed record PleskLimits(
    long? DiskBytes,
    long? TrafficBytes,
    int? Mailboxes,
    int? Databases,
    int? Sites);
