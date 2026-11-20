namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>A subscription as the account listing reads it.</summary>
/// <param name="Id">Plesk's id of the subscription; the listing is ordered by it and its cursor is one.</param>
/// <param name="OwnerLogin">The login of the customer that owns it, which is the service's provisioning reference.</param>
/// <param name="Domain">The subscription's primary domain.</param>
/// <param name="IsSuspended">Whether the subscription is disabled.</param>
public sealed record PleskListedAccount(int Id, string OwnerLogin, string Domain, bool IsSuspended);
