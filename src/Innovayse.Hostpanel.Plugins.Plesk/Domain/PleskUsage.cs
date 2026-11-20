namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The resource figures of a subscription, in bytes.</summary>
/// <param name="DiskUsedBytes">The disk space in use, or null when Plesk reports none.</param>
/// <param name="DiskLimitBytes">The disk quota, or null when the subscription has none.</param>
/// <param name="TrafficUsedBytes">The traffic, in and out, since the start of the period asked for.</param>
/// <param name="TrafficLimitBytes">The traffic quota of a month, or null when the subscription has none.</param>
public sealed record PleskUsage(
    long? DiskUsedBytes,
    long? DiskLimitBytes,
    long TrafficUsedBytes,
    long? TrafficLimitBytes);
