using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Application.Interfaces;

/// <summary>
/// The port to the Plesk XML API, one server per call. A write answers whether Plesk accepted it; a read answers a
/// <see cref="PleskLookup{T}"/> that tells "found", "positively absent" and "cannot tell" apart, so a failed read can
/// never convince a caller that an account is gone. Plesk's own error text never crosses this port: it can carry a
/// login or a domain. When Plesk cannot be reached or does not answer like Plesk, every member throws
/// <see cref="PleskApiException"/>.
/// </summary>
public interface IPleskApi
{
    /// <summary>Reads the server's version and customer count, which also proves the key works.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The details; "unknown" when Plesk refused the request, for example because it refused the
    /// key.
    /// </returns>
    Task<PleskLookup<PleskServerInfo>> GetServerInfoAsync(PleskConnection connection, CancellationToken ct);

    /// <summary>Looks a customer up by login.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The customer, a positive "not found", or "unknown".</returns>
    Task<PleskLookup<PleskCustomer>> FindCustomerAsync(PleskConnection connection, string login, CancellationToken ct);

    /// <summary>Creates a customer with the client's name and address.</summary>
    /// <param name="connection">The server to create it on.</param>
    /// <param name="customer">The login, password, display name and address; none of it is logged.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    Task<bool> AddCustomerAsync(PleskConnection connection, PleskNewCustomer customer, CancellationToken ct);

    /// <summary>Disables or re-enables a customer, which disables or re-enables its subscriptions too.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="suspended">Whether the customer is to be disabled.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when Plesk accepted it; Plesk accepts it too when the customer is already in
    /// that state.
    /// </returns>
    Task<bool> SetCustomerSuspendedAsync(PleskConnection connection, string login, bool suspended,
        CancellationToken ct);

    /// <summary>Changes a customer's panel password.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="password">The new password; never logged.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    Task<bool> SetCustomerPasswordAsync(PleskConnection connection, string login, string password,
        CancellationToken ct);

    /// <summary>Removes a customer together with every subscription it owns.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    Task<bool> DeleteCustomerAsync(PleskConnection connection, string login, CancellationToken ct);

    /// <summary>Looks up the subscription a customer owns.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="ownerLogin">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The customer's primary subscription, the one with the lowest id, which is the one the service was made with
    /// when the customer owns more than one; "not found" when the customer has none or does not exist; "unknown" when
    /// the reply could not be used.
    /// </returns>
    Task<PleskLookup<PleskSubscription>> FindSubscriptionAsync(PleskConnection connection, string ownerLogin,
        CancellationToken ct);

    /// <summary>Reads one page of the subscriptions the server holds.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="afterId">The id of the last subscription of the previous page, or 0 for the first page.</param>
    /// <param name="pageSize">The most subscriptions the page holds.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page, by ascending id; "unknown" when the reply could not be used.</returns>
    Task<PleskLookup<PleskAccountPage>> ListSubscriptionsAsync(PleskConnection connection, int afterId, int pageSize,
        CancellationToken ct);

    /// <summary>Reads the disk and traffic figures and the quotas of a customer's primary subscription.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="ownerLogin">The customer's login.</param>
    /// <param name="trafficSince">The first day the traffic is counted from.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The figures, a positive "not found" when there is no subscription, or "unknown".</returns>
    Task<PleskLookup<PleskUsage>> FindUsageAsync(PleskConnection connection, string ownerLogin, DateOnly trafficSince,
        CancellationToken ct);

    /// <summary>Creates a subscription with a web space on the given service plan.</summary>
    /// <param name="connection">The server to create it on.</param>
    /// <param name="subscription">What the subscription is made of.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Whether Plesk accepted it and, when it did not, its error code, which the plugin turns into a refusal
    /// reason.
    /// </returns>
    Task<PleskCommandResult> AddSubscriptionAsync(PleskConnection connection, PleskNewSubscription subscription,
        CancellationToken ct);

    /// <summary>Lists the service plans the server holds, with the limits each sets.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The plans, none at all for a server without any; "unknown" when Plesk refused. It is never "not found".
    /// </returns>
    Task<PleskLookup<IReadOnlyList<PleskPlan>>> ListPlansAsync(PleskConnection connection, CancellationToken ct);

    /// <summary>Looks up a service plan's guid by its name.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="planName">The plan's name, as the product's package names it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The plan's guid, a positive "not found", or "unknown".</returns>
    Task<PleskLookup<string>> FindPlanGuidAsync(PleskConnection connection, string planName, CancellationToken ct);

    /// <summary>Moves a customer's subscription onto another service plan.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="ownerLogin">The customer's login.</param>
    /// <param name="planGuid">The guid of the plan to switch to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    Task<bool> SwitchSubscriptionPlanAsync(PleskConnection connection, string ownerLogin, string planGuid,
        CancellationToken ct);

    /// <summary>Changes the password of the system (FTP/SSH) user of a customer's subscription.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="ownerLogin">The customer's login.</param>
    /// <param name="password">The new password; never logged.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when Plesk accepted it.</returns>
    Task<bool> SetSystemUserPasswordAsync(PleskConnection connection, string ownerLogin, string password,
        CancellationToken ct);

    /// <summary>Opens a panel session for a customer, valid only from the given browser address.</summary>
    /// <param name="connection">The server the customer is on.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="userIp">The address of the browser that will enter the session.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The session id; "unknown" when Plesk refused or answered no id.</returns>
    Task<PleskLookup<string>> CreateSessionAsync(PleskConnection connection, string login, string userIp,
        CancellationToken ct);

    /// <summary>Picks the address a new subscription is hosted on, from the addresses Plesk itself knows.</summary>
    /// <param name="connection">The server to ask.</param>
    /// <param name="preferred">The server's address as staff entered it, or null.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <paramref name="preferred"/> when Plesk lists it, otherwise the first shared address Plesk lists; "not found"
    /// when it lists none; "unknown" when Plesk refused.
    /// </returns>
    Task<PleskLookup<string>> FindHostingIpAsync(PleskConnection connection, string? preferred, CancellationToken ct);
}
