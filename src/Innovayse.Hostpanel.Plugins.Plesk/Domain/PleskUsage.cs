namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The resource figures of a subscription, in bytes.</summary>
/// <param name="DiskUsedBytes">The disk space in use, or null when Plesk reports none.</param>
/// <param name="TrafficUsedBytes">The traffic, in and out, since the start of the period asked for.</param>
/// <param name="Limits">The quotas of the subscription; a quota it does not have is null.</param>
public sealed record PleskUsage(
    long? DiskUsedBytes,
    long TrafficUsedBytes,
    PleskLimits Limits);
