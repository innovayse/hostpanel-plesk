namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>One page of the subscriptions a server holds.</summary>
/// <param name="Accounts">The subscriptions of the page, by ascending id.</param>
/// <param name="HasMore">Whether the server holds subscriptions with a higher id than the last of the page.</param>
public sealed record PleskAccountPage(IReadOnlyList<PleskListedAccount> Accounts, bool HasMore);
