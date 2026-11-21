namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>A service plan of a Plesk server.</summary>
/// <param name="Name">The plan's name, as a product's package names it.</param>
/// <param name="Limits">The limits the plan sets.</param>
public sealed record PleskPlan(string Name, PleskLimits Limits);
