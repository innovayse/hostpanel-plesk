using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.Plesk.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Plesk.Application;

/// <summary>
/// Plesk as a hosting control panel plugin. This is the entry point named in <c>plugin.json</c>: it holds the account
/// operations of <see cref="IProvisioningPanelPlugin"/>, the login details of
/// <see cref="IProvisioningPanelLoginPlugin"/> and the package listing of
/// <see cref="IProvisioningPanelPackagesPlugin"/>, the single account read of
/// <see cref="IProvisioningPanelAccountPlugin"/> and the name check of
/// <see cref="IProvisioningPanelAccountRulesPlugin"/> against <see cref="IPleskApi"/>, and is the one place that
/// composes the Infrastructure client, since the host builds the plugin from its configuration and the transport.
/// </summary>
/// <remarks>
/// <para>
/// <b>One Plesk customer and one subscription per service.</b> The service's username is the customer's login, its
/// system user and its provisioning reference; the product's package names the service plan. Suspending, unsuspending
/// and terminating act on the customer, which carries its subscription with it.
/// </para>
/// <para>
/// <b>A refusal is not always a failure.</b> A retry after a lost answer meets the customer or the subscription the
/// first attempt already made, and a suspend, unsuspend or terminate can find the account already as asked. After a
/// refusal the plugin asks Plesk what the account looks like and answers from what it finds. Plesk's "already exists"
/// code is not trusted on its own (it is also used for other refusals), so the lookup decides every time.
/// </para>
/// <para>
/// <b>Unknown is not refused.</b> When Plesk cannot be reached, or its answer leaves the state of the account open, the
/// operation throws <see cref="PleskApiException"/> and the host retries it. Only a refusal Plesk positively gave is an
/// outcome. A key Plesk refuses (HTTP 401 or 403, or an access code of <see cref="PleskErrorCodes"/>) is such an
/// answer: every operation answers it as <see cref="PanelRefusalReason.AccessDenied"/>, and the connection test names
/// it <see cref="PanelConnectionOutcome.AuthenticationFailed"/>.
/// </para>
/// <para>
/// <b>Refusal reasons.</b> Input the XML API cannot carry (see <see cref="PleskInputRules"/>) in a user name, domain,
/// password or package is refused before anything is sent, as <see cref="PanelRefusalReason.UsernameInvalid"/>,
/// <see cref="PanelRefusalReason.DomainInvalid"/>, <see cref="PanelRefusalReason.PasswordRejected"/> or
/// <see cref="PanelRefusalReason.PackageUnknown"/>.
/// A refused subscription is <see cref="PanelRefusalReason.DomainInvalid"/> when Plesk answers
/// <see cref="PleskErrorCodes.NameRefused"/>, and <see cref="PanelRefusalReason.PackageUnknown"/> when it positively
/// holds no such plan. Every other refusal stays <see cref="PanelRefusalReason.Other"/>, because the plugin has no live
/// Plesk server to verify more codes against: a customer or system user password Plesk refuses, a customer it refuses
/// to create or change, no shared address on the node, a server with no usable key or address (a misconfiguration, not
/// denied credentials), and a single sign-on address no browser can have (the SDK has no reason for it).
/// </para>
/// </remarks>
public sealed class PleskProvisioningProvider
    : ProvisioningProviderBase, IProvisioningPanelLoginPlugin, IProvisioningPanelPackagesPlugin,
        IProvisioningPanelAccountPlugin, IProvisioningPanelAccountRulesPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "plesk";

    /// <summary>The panel page that enters a session opened over the API, followed by its id.</summary>
    private const string SessionEntryPath = "/enterprise/rsession_init.php?PLESKSESSID=";

    /// <summary>
    /// The parameter of the session entry page that names the panel page to open after the sign in. Since Plesk 12.5 it
    /// takes a path inside the panel.
    /// </summary>
    private const string RedirectParameter = "&success_redirect_url=";

    /// <summary>
    /// The reason given for every refusal the plugin has no explanation for (see the remarks of the class): the SDK's
    /// catch-all, named once so each place that gives it says so.
    /// </summary>
    private const PanelRefusalReason UnexplainedRefusal = PanelRefusalReason.Other;

    /// <summary>
    /// How many subscriptions one page of the account listing holds. Plesk cannot page its answer, so the page bounds
    /// what the host receives and reconciles at once, not what the plugin reads.
    /// </summary>
    private const int ListPageSize = 100;

    /// <summary>The Plesk XML API port.</summary>
    private readonly IPleskApi _api;

    /// <summary>The clock the usage reads take their moment from.</summary>
    private readonly TimeProvider _clock;

    /// <summary>Initializes the plugin; called by the plugin activator via ActivatorUtilities.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings; Plesk has none of its
    /// own.</param>
    /// <param name="logger">Records each operation by service id or account reference, never by domain or panel
    /// text.</param>
    /// <param name="transport">The host's door to the network; every request to Plesk is sent on a client it
    /// creates.</param>
    public PleskProvisioningProvider(IConfiguration configuration, ILogger<PleskProvisioningProvider> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System)
    {
    }

    /// <summary>Initializes the plugin with a clock; the tests give it a fixed one.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings; Plesk has none of its
    /// own.</param>
    /// <param name="logger">Records each operation by service id or account reference, never by domain or panel
    /// text.</param>
    /// <param name="transport">The host's door to the network; every request to Plesk is sent on a client it
    /// creates.</param>
    /// <param name="clock">The clock the usage reads take their moment from.</param>
    internal PleskProvisioningProvider(IConfiguration configuration, ILogger<PleskProvisioningProvider> logger,
        IPanelTransport transport, TimeProvider clock)
        : base(PluginId, configuration, logger)
    {
        _api = new PleskApiClient(transport, Logger);
        _clock = clock;
    }

    /// <summary>Creates the customer and its subscription for a service.</summary>
    /// <param name="context">The server, service, client, package, domain, user name and initial password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Created with the username as the reference; AlreadyApplied when a customer with the username is already there,
    /// with its subscription's domain (or none) for the host to judge; Refused otherwise, and always for a reseller
    /// account, which the customer packets of the plugin cannot make.
    /// </returns>
    /// <remarks>
    /// <para>
    /// An existing customer is never built on. Plesk cannot say who made it, so a customer that already holds the
    /// username is reported, with the domain of its subscription, and the host adopts it only when that domain is the
    /// service's own. A customer with no subscription is reported with no domain, which the host treats as a conflict
    /// for staff: adding this service's subscription to a stranger's customer would hand them the client's site, and a
    /// later terminate would delete the stranger's account.
    /// </para>
    /// <para>
    /// The customer this call made is removed again only when Plesk positively refused the subscription and positively
    /// holds none. A lost answer is not a refusal: the subscription may well exist, so the call throws and the retry
    /// finds it.
    /// </para>
    /// </remarks>
    public Task<PanelCreateResult> CreateAccountAsync(PanelCreateAccountContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => CreateAccountCoreAsync(context, ct), PanelCreateResult.Refused);
    }

    /// <summary>The work of <see cref="CreateAccountAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelCreateResult> CreateAccountCoreAsync(
        PanelCreateAccountContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelCreateResult.Refused(UnexplainedRefusal);
        }

        if (context.Level is PanelAccountLevel.Reseller)
        {
            // The plugin has no reseller accounts, and a customer made in their place would hand the client the wrong
            // kind of account, so the order is refused.
            Logger.LogWarning("Plesk provisioning for service {ServiceId} refused: reseller accounts are not " +
                "supported.", context.Service.ServiceId);
            return PanelCreateResult.Refused(UnexplainedRefusal);
        }

        if (RefusalFor(context) is { } refusal)
        {
            return PanelCreateResult.Refused(refusal);
        }

        var serviceId = context.Service.ServiceId;
        var ip = await _api.FindHostingIpAsync(connection, context.Server.IpAddress, ct);
        if (ip.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        if (ip.Value is not { } address)
        {
            Logger.LogWarning("Plesk provisioning for service {ServiceId} found no shared IP address.", serviceId);
            return PanelCreateResult.Refused(UnexplainedRefusal);
        }

        if (!await _api.AddCustomerAsync(connection, CustomerOf(context), ct))
        {
            return await ReportExistingCustomerAsync(connection, context, ct);
        }

        var subscription = new PleskNewSubscription(
            context.Username, context.DomainName, address, context.Package.Name, context.Username, context.Password);
        var added = await _api.AddSubscriptionAsync(connection, subscription, ct);
        if (added.IsSuccess)
        {
            Logger.LogInformation("Plesk account created for service {ServiceId}.", serviceId);
            return PanelCreateResult.Created(context.Username, connection.BaseUrl);
        }

        var lookup = await _api.FindSubscriptionAsync(connection, context.Username, ct);
        if (lookup.Value is { } made)
        {
            Logger.LogInformation("Plesk subscription for service {ServiceId} was made despite the refusal.",
                serviceId);
            return PanelCreateResult.AlreadyExists(context.Username, made.Domain, connection.BaseUrl);
        }

        if (lookup.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        // A refused order (a prohibited domain, an unknown plan) leaves nothing behind on the panel and holds no
        // licence slot.
        if (!await _api.DeleteCustomerAsync(connection, context.Username, ct))
        {
            Logger.LogWarning("Plesk customer of service {ServiceId} could not be removed after its subscription was " +
                "refused.", serviceId);
        }

        Logger.LogWarning("Plesk refused to create the subscription for service {ServiceId}.", serviceId);
        var reason = await ExplainRefusedOrderAsync(connection, context.Package, added.ErrorCode, ct);
        return PanelCreateResult.Refused(reason);
    }

    /// <summary>Suspends the service's customer, and with it the subscription.</summary>
    /// <param name="context">The server, the account and the host's reason, which Plesk has no field for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, AlreadyApplied when the customer was already disabled, NotFound or Refused.</returns>
    public Task<PanelActionResult> SuspendAccountAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => SuspendAccountCoreAsync(context, ct), PanelActionResult.Refused);
    }

    /// <summary>The work of <see cref="SuspendAccountAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelActionResult> SuspendAccountCoreAsync(PanelSuspendContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelActionResult.Refused(UnexplainedRefusal);
        }

        return await SetSuspendedAsync(connection, AccountOf(context.Service), true, ct);
    }

    /// <summary>Re-enables the service's customer, and with it the subscription.</summary>
    /// <param name="context">The server and the account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, AlreadyApplied when the customer was already active, NotFound or Refused.</returns>
    public Task<PanelActionResult> UnsuspendAccountAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => UnsuspendAccountCoreAsync(context, ct), PanelActionResult.Refused);
    }

    /// <summary>The work of <see cref="UnsuspendAccountAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelActionResult> UnsuspendAccountCoreAsync(PanelAccountContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelActionResult.Refused(UnexplainedRefusal);
        }

        return await SetSuspendedAsync(connection, AccountOf(context.Service), false, ct);
    }

    /// <summary>Removes the service's customer together with its subscription.</summary>
    /// <param name="context">The server, the account and the host's reason, which Plesk has no field for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Succeeded; AlreadyApplied when Plesk positively reports the customer gone; Refused when it refuses and
    /// the customer remains.
    /// </returns>
    public Task<PanelActionResult> TerminateAccountAsync(PanelTerminateContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => TerminateAccountCoreAsync(context, ct), PanelActionResult.Refused);
    }

    /// <summary>The work of <see cref="TerminateAccountAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelActionResult> TerminateAccountCoreAsync(PanelTerminateContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelActionResult.Refused(UnexplainedRefusal);
        }

        var login = AccountOf(context.Service);
        if (await _api.DeleteCustomerAsync(connection, login, ct))
        {
            Logger.LogInformation("Plesk account {User} terminated.", login);
            return PanelActionResult.Done();
        }

        // The wanted state, no account, may already be reached: only a positive "not found" says so.
        if (await FindCustomerAsync(connection, login, ct) is null)
        {
            Logger.LogInformation("Plesk account {User} was already removed.", login);
            return PanelActionResult.AlreadyDone();
        }

        return PanelActionResult.Refused(UnexplainedRefusal);
    }

    /// <summary>Moves the service's subscription onto another service plan.</summary>
    /// <param name="context">The server, the account and the new package, which names the service plan.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, NotFound, or Refused (PackageUnknown for a plan Plesk does not have).</returns>
    public Task<PanelActionResult> ChangePackageAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => ChangePackageCoreAsync(context, ct), PanelActionResult.Refused);
    }

    /// <summary>The work of <see cref="ChangePackageAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelActionResult> ChangePackageCoreAsync(
        PanelChangePackageContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelActionResult.Refused(UnexplainedRefusal);
        }

        if (!PleskInputRules.IsSendable(context.Package.Name))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var plan = await _api.FindPlanGuidAsync(connection, context.Package.Name, ct);
        if (plan.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        if (plan.Value is not { } guid)
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var login = AccountOf(context.Service);
        if (await _api.SwitchSubscriptionPlanAsync(connection, login, guid, ct))
        {
            Logger.LogInformation("Plesk package changed for {User}.", login);
            return PanelActionResult.Done();
        }

        return await ActionNotFoundOrRefusedAsync(connection, login, ct);
    }

    /// <summary>Changes the service's password on the panel and for its system (FTP/SSH) user.</summary>
    /// <param name="context">The server, the account and the new password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, NotFound or Refused.</returns>
    /// <exception cref="PleskApiException">
    /// The panel password changed and the system user's did not: the change is unfinished, not refused.
    /// </exception>
    /// <remarks>
    /// The account is created with one password for both, so both change together; otherwise FTP and SSH would keep a
    /// password the client can no longer see anywhere. Plesk has no call that changes both, and the old password is
    /// not known, so the first step cannot be undone. A refusal of the first step changed nothing and is answered as
    /// one. A refusal of the second step leaves the account half way, so it is thrown as an unfinished operation: the
    /// host retries, and a repeat sets both again.
    /// </remarks>
    public Task<PanelActionResult> ChangePasswordAsync(PanelChangePasswordContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => ChangePasswordCoreAsync(context, ct), PanelActionResult.Refused);
    }

    /// <summary>The work of <see cref="ChangePasswordAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelActionResult> ChangePasswordCoreAsync(
        PanelChangePasswordContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelActionResult.Refused(UnexplainedRefusal);
        }

        if (!PleskInputRules.IsSendable(context.NewPassword))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PasswordRejected);
        }

        var login = AccountOf(context.Service);
        if (!await _api.SetCustomerPasswordAsync(connection, login, context.NewPassword, ct))
        {
            return await ActionNotFoundOrRefusedAsync(connection, login, ct);
        }

        if (!await _api.SetSystemUserPasswordAsync(connection, login, context.NewPassword, ct))
        {
            // The panel password has changed and the system user's has not, so the account is half way: a refusal would
            // tell the host nothing changed and it would stop. The operation is unfinished, and the retry sets both
            // again (the first step is safe to repeat).
            Logger.LogWarning("Plesk changed the password of {User} but refused the system user password.", login);
            throw PleskApiException.Undecided();
        }

        Logger.LogInformation("Plesk password changed for {User}.", login);
        return PanelActionResult.Done();
    }

    /// <summary>Opens a Plesk session for the service's customer and returns the link that enters it.</summary>
    /// <param name="context">
    /// The server, the account, the address of the browser that will open the link and, optionally, the panel page it
    /// opens on.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The panel's session entry link, e.g.
    /// <c>https://plesk.example.com:8443/enterprise/rsession_init.php?PLESKSESSID=...</c>;
    /// NotFound; or Refused when no browser can have the caller's address (unknown, loopback, unspecified, link-local,
    /// multicast, reserved or cloud metadata) or Plesk refuses the session.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Plesk's <c>server.create_session</c> binds the session to the browser's address and refuses it from any other,
    /// so a link issued without that address could not work and is never issued.
    /// </para>
    /// <para>
    /// A target path that <see cref="PleskTargetPath"/> accepts is passed to the session entry page as the page to
    /// open. One it refuses is ignored and the link opens the landing page, as the SDK asks of a plugin that cannot
    /// map a target; it never reaches Plesk, so it cannot lead the browser anywhere but into the panel.
    /// </para>
    /// </remarks>
    public Task<PanelSsoResult> CreateSsoLinkAsync(PanelSsoContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => CreateSsoLinkCoreAsync(context, ct), PanelSsoResult.Refused);
    }

    /// <summary>The work of <see cref="CreateSsoLinkAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelSsoResult> CreateSsoLinkCoreAsync(PanelSsoContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelSsoResult.Refused(UnexplainedRefusal);
        }

        var login = AccountOf(context.Service);
        if (PleskBrowserAddress.Parse(context.CallerIp) is not { } browser)
        {
            // Loopback or unspecified is never a browser: the trusted-proxy step did not resolve the visitor, and a
            // session bound to it could not be opened. The SDK has no refusal reason for it, so it is Other; an account
            // Plesk does not hold is still NotFound, whatever the address.
            Logger.LogWarning("Plesk SSO for {User} refused: no browser has the caller's address; check the trusted " +
                "proxies.", login);
            return await SsoNotFoundOrRefusedAsync(connection, login, ct);
        }

        if (browser.IsPrivate)
        {
            // Legitimate on a private network, but also what a proxy that was not trusted looks like.
            Logger.LogWarning("Plesk SSO for {User} binds the session to a private address; if the link fails, check " +
                "the trusted proxies.", login);
        }

        var session = await _api.CreateSessionAsync(connection, login, browser.Text, ct);
        if (session.Value is not { } sessionId)
        {
            return await SsoNotFoundOrRefusedAsync(connection, login, ct);
        }

        Logger.LogInformation("Plesk session opened for {User}.", login);
        var link = $"{connection.BaseUrl}{SessionEntryPath}{Uri.EscapeDataString(sessionId)}";
        if (context.TargetPath is null)
        {
            return PanelSsoResult.Issued(link);
        }

        if (!PleskTargetPath.IsValid(context.TargetPath))
        {
            Logger.LogWarning("Plesk SSO for {User} ignored a target path that is not a panel page.", login);
            return PanelSsoResult.Issued(link);
        }

        return PanelSsoResult.Issued($"{link}{RedirectParameter}{Uri.EscapeDataString(context.TargetPath)}");
    }

    /// <summary>Reports the disk, traffic and quota figures of an account's primary subscription.</summary>
    /// <param name="context">The server and the account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The disk in use and its quota, and the traffic of the current month (UTC) and its quota; a quota is absent when
    /// the subscription has none, and the quotas of mailboxes, databases and domains. No count in use is reported:
    /// Plesk gives none in the answer the plugin reads. NotFound when Plesk holds no subscription for the account.
    /// </returns>
    /// <exception cref="PleskApiException">Plesk's answer does not say what the subscription uses.</exception>
    public Task<PanelUsageResult> GetUsageAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => GetUsageCoreAsync(context, ct), PanelUsageResult.Refused);
    }

    /// <summary>The work of <see cref="GetUsageAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelUsageResult> GetUsageCoreAsync(PanelAccountContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelUsageResult.Refused(UnexplainedRefusal);
        }

        var now = _clock.GetUtcNow();
        var usage = await _api.FindUsageAsync(connection, AccountOf(context.Service), PleskTrafficPeriod.StartOf(now),
            ct);
        if (usage.Value is { } figures)
        {
            return PanelUsageResult.Read(new PanelUsage(
                figures.DiskUsedBytes,
                figures.Limits.DiskBytes,
                figures.TrafficUsedBytes,
                figures.Limits.TrafficBytes,
                now)
            {
                MailboxesLimit = figures.Limits.Mailboxes,
                DatabasesLimit = figures.Limits.Databases,
                DomainsLimit = figures.Limits.Sites,
            });
        }

        return usage.Outcome is PleskLookupOutcome.NotFound
            ? PanelUsageResult.NotFound()
            : throw PleskApiException.Undecided();
    }

    /// <summary>Checks that the saved key reaches the Plesk server, and reads its version and customer count.</summary>
    /// <param name="context">The server to test.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Connected with the version and the customer count; NotConfigured when the server has no key or no usable
    /// address; AuthenticationFailed when Plesk refused the key; Unreachable when it did not answer like Plesk.
    /// </returns>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(PanelTestConnectionContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }

        try
        {
            var info = await _api.GetServerInfoAsync(connection, ct);
            return info.Value is { } found
                ? PanelConnectionTestResult.Connected(found.Version, found.CustomerCount)
                : PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (PleskApiException ex)
        {
            // The exception type and the HTTP status only, never a message: the connection test is the one place an
            // unreachable panel is an answer.
            Logger.LogWarning(
                "Plesk connection test failed for server {ServerId} ({ErrorType}, HTTP {HttpStatus}).",
                context.Server.ServerId,
                ex.GetType().Name,
                ex.HttpStatus);
            return PanelConnectionTestResult.Failed(ex.IsAuthenticationRefusal
                ? PanelConnectionOutcome.AuthenticationFailed : PanelConnectionOutcome.Unreachable);
        }
    }

    /// <summary>Lists the subscriptions Plesk holds, one page at a time, so the host can reconcile its services.</summary>
    /// <param name="context">The server and the cursor of the page wanted.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A page of accounts by ascending subscription id, each with its customer's login as the reference, its domain and
    /// whether it is suspended, and the cursor of the next page (the last id) unless this is the last page. Refused
    /// when the cursor is not one this plugin returned, and always for the reseller level, which the plugin does not
    /// support.
    /// </returns>
    /// <exception cref="PleskApiException">Plesk's answer could not be read as a list of subscriptions.</exception>
    public Task<PanelAccountListResult> ListAccountsAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => ListAccountsCoreAsync(context, ct), PanelAccountListResult.Refused);
    }

    /// <summary>The work of <see cref="ListAccountsAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<PanelAccountListResult> ListAccountsCoreAsync(
        PanelListAccountsContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return PanelAccountListResult.Refused(UnexplainedRefusal);
        }

        if (context.Level is PanelAccountLevel.Reseller)
        {
            // Resellers are not listed: listing the customers' subscriptions in their place would give the host
            // accounts of the wrong kind to reconcile.
            Logger.LogWarning("Plesk account listing refused: reseller accounts are not supported.");
            return PanelAccountListResult.Refused(UnexplainedRefusal);
        }

        var afterId = 0;
        if (context.Cursor is not null
            && !int.TryParse(context.Cursor, NumberStyles.None, CultureInfo.InvariantCulture, out afterId))
        {
            return PanelAccountListResult.Refused(UnexplainedRefusal);
        }

        var lookup = await _api.ListSubscriptionsAsync(connection, afterId, ListPageSize, ct);
        if (lookup.Value is not { } page)
        {
            throw PleskApiException.Undecided();
        }

        var accounts = page.Accounts
            .Select(a => new PanelAccount(a.OwnerLogin, a.Domain,
                a.IsSuspended ? PanelAccountStatus.Suspended : PanelAccountStatus.Active, null, connection.BaseUrl))
            .ToList();
        var next = page.HasMore ? page.Accounts[^1].Id.ToString(CultureInfo.InvariantCulture) : null;
        return PanelAccountListResult.Page(accounts, next);
    }

    /// <summary>Lists the service plans of the server, so staff can pick one when they map a product.</summary>
    /// <param name="context">The server whose plans are wanted.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Each plan with the quotas it sets (disk, traffic, mailboxes, databases and domains; a quota the plan does not
    /// have is absent, and so is the inode quota, which Plesk does not have); Refused when the server has no usable key
    /// or address.
    /// </returns>
    /// <exception cref="PleskApiException">Plesk's answer could not be read as a list of plans.</exception>
    public Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> ListPackagesAsync(
        PanelListPackagesContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => ListPackagesCoreAsync(context, ct),
            ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Refused);
    }

    /// <summary>The work of <see cref="ListPackagesAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> ListPackagesCoreAsync(
        PanelListPackagesContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Refused(UnexplainedRefusal);
        }

        var lookup = await _api.ListPlansAsync(connection, ct);
        if (lookup.Value is not { } plans)
        {
            throw PleskApiException.Undecided();
        }

        IReadOnlyList<PanelPackageDetails> packages = plans
            .Select(p => new PanelPackageDetails(p.Name, p.Limits.DiskBytes, p.Limits.TrafficBytes, null,
                p.Limits.Mailboxes, p.Limits.Databases, p.Limits.Sites))
            .ToList();
        return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Done(packages);
    }

    /// <summary>Reads how the client signs in to Plesk for an account.</summary>
    /// <param name="context">The server and the account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The customer's login, the domain of its primary subscription (none when it has none), the server's address and
    /// the panel's sign-in address; NotFound when Plesk positively holds no such customer. The password is never
    /// revealed: Plesk stores none that can be read.
    /// </returns>
    /// <exception cref="PleskApiException">Plesk's answer does not say whether the customer exists.</exception>
    public Task<ValueResult<PanelLoginDetails, PanelRefusalReason>> GetLoginDetailsAsync(
        PanelAccountContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => GetLoginDetailsCoreAsync(context, ct),
            ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused);
    }

    /// <summary>The work of <see cref="GetLoginDetailsAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<ValueResult<PanelLoginDetails, PanelRefusalReason>> GetLoginDetailsCoreAsync(
        PanelAccountContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(UnexplainedRefusal);
        }

        var login = AccountOf(context.Service);
        if (await FindCustomerAsync(connection, login, ct) is null)
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.NotFound();
        }

        var subscription = await _api.FindSubscriptionAsync(connection, login, ct);
        if (subscription.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        return ValueResult<PanelLoginDetails, PanelRefusalReason>.Done(new PanelLoginDetails(
            login, null, subscription.Value?.Domain, context.Server.IpAddress, connection.BaseUrl));
    }

    /// <summary>Reads one account: its status, its primary domain and the panel's address.</summary>
    /// <param name="context">The server and the account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Succeeded with the account (the package is not reported, because reading a subscription's plan costs a second
    /// lookup the host does not need); NotFound when Plesk positively holds no such customer; Refused when the
    /// server has no usable key or address.
    /// </returns>
    /// <exception cref="PleskApiException">Plesk's answer does not say whether the customer exists.</exception>
    public Task<ValueResult<PanelAccount, PanelRefusalReason>> GetAccountAsync(
        PanelAccountContext context, CancellationToken ct)
    {
        return RefuseWhenKeyRefusedAsync(() => GetAccountCoreAsync(context, ct),
            ValueResult<PanelAccount, PanelRefusalReason>.Refused);
    }

    /// <summary>The work of <see cref="GetAccountAsync"/>.</summary>
    /// <param name="context">The call's context, as the public method received it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the call.</returns>
    private async Task<ValueResult<PanelAccount, PanelRefusalReason>> GetAccountCoreAsync(
        PanelAccountContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryConnect(context.Server, out var connection))
        {
            return ValueResult<PanelAccount, PanelRefusalReason>.Refused(UnexplainedRefusal);
        }

        var login = AccountOf(context.Service);
        if (await FindCustomerAsync(connection, login, ct) is not { } customer)
        {
            return ValueResult<PanelAccount, PanelRefusalReason>.NotFound();
        }

        var subscription = await _api.FindSubscriptionAsync(connection, login, ct);
        if (subscription.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        return ValueResult<PanelAccount, PanelRefusalReason>.Done(new PanelAccount(
            login, subscription.Value?.Domain,
            customer.IsSuspended ? PanelAccountStatus.Suspended : PanelAccountStatus.Active, null, connection.BaseUrl));
    }

    /// <summary>Checks a user name and a primary domain against what the plugin can send to Plesk.</summary>
    /// <param name="context">The names to check; a null name is not checked.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Whether each name is accepted. A name is refused when it is blank or holds a value the XML API cannot carry
    /// (see <see cref="PleskInputRules"/>), the same rule a create applies, so a name accepted here is never refused
    /// for its form there. Plesk's own naming rules are not repeated, and nothing is sent to Plesk.
    /// </returns>
    public Task<PanelAccountNamesCheck> CheckAccountNamesAsync(PanelAccountNamesContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.FromResult(new PanelAccountNamesCheck(
            context.Username is null || IsAcceptableName(context.Username),
            context.DomainName is null || IsAcceptableName(context.DomainName)));
    }

    /// <summary>Tells whether a name is worth sending to Plesk.</summary>
    /// <param name="name">The user name or domain.</param>
    /// <returns><see langword="true"/> when the name is not blank and the packet can carry it.</returns>
    private static bool IsAcceptableName(string name)
    {
        return !string.IsNullOrWhiteSpace(name) && PleskInputRules.IsSendable(name);
    }

    /// <summary>Finds the reason a create's values cannot be sent to Plesk at all.</summary>
    /// <param name="context">The create.</param>
    /// <returns>
    /// The reason that names the first value the XML API cannot carry; null when every value can be
    /// sent.
    /// </returns>
    private static PanelRefusalReason? RefusalFor(PanelCreateAccountContext context)
    {
        if (!PleskInputRules.IsSendable(context.Username))
        {
            return PanelRefusalReason.UsernameInvalid;
        }

        if (!PleskInputRules.IsSendable(context.DomainName))
        {
            return PanelRefusalReason.DomainInvalid;
        }

        if (!PleskInputRules.IsSendable(context.Password))
        {
            return PanelRefusalReason.PasswordRejected;
        }

        return PleskInputRules.IsSendable(context.Package.Name) ? null : PanelRefusalReason.PackageUnknown;
    }

    /// <summary>Builds the customer a create makes, with the client's name and address when the host gave them.</summary>
    /// <param name="context">The create.</param>
    /// <returns>
    /// The customer. A client name or address Plesk cannot carry (blank, or with a character the packet cannot hold) is
    /// left out rather than refusing the order: the name falls back to the login, which Plesk requires something for,
    /// and the address is simply not sent.
    /// </returns>
    private static PleskNewCustomer CustomerOf(PanelCreateAccountContext context)
    {
        var name = context.Client.Name;
        var email = context.Client.Email;
        return new PleskNewCustomer(
            context.Username,
            context.Password,
            !string.IsNullOrWhiteSpace(name) && PleskInputRules.IsSendable(name) ? name.Trim() : context.Username,
            !string.IsNullOrWhiteSpace(email) && PleskInputRules.IsSendable(email) ? email.Trim() : null);
    }

    /// <summary>Reads the customer login of a service: the provisioning reference the create returned.</summary>
    /// <param name="service">The service and its account.</param>
    /// <returns>The customer's login.</returns>
    /// <exception cref="ArgumentException">
    /// The service has no provisioning reference, which only a create may lack, or
    /// it is not one this plugin returned.
    /// </exception>
    private static string AccountOf(PanelService service)
    {
        var login = service.ProvisioningRef ?? throw new ArgumentException("An operation on an account needs its " +
            "provisioning reference.", nameof(service));
        return !PleskInputRules.IsSendable(login)
            ? throw new ArgumentException("The provisioning reference is not one this plugin returned.",
                nameof(service))
            : login;
    }

    /// <summary>Reports a customer that already holds the username, without touching it.</summary>
    /// <param name="connection">The server.</param>
    /// <param name="context">The create whose customer could not be made.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// AlreadyApplied with its subscription's domain, or with none when it has no subscription; Refused when
    /// no such customer exists.
    /// </returns>
    private async Task<PanelCreateResult> ReportExistingCustomerAsync(PleskConnection connection,
        PanelCreateAccountContext context, CancellationToken ct)
    {
        if (await FindCustomerAsync(connection, context.Username, ct) is null)
        {
            Logger.LogWarning("Plesk refused to create the customer for service {ServiceId}.",
                context.Service.ServiceId);
            return PanelCreateResult.Refused(UnexplainedRefusal);
        }

        var subscription = await _api.FindSubscriptionAsync(connection, context.Username, ct);
        if (subscription.Outcome is PleskLookupOutcome.Unknown)
        {
            throw PleskApiException.Undecided();
        }

        Logger.LogInformation("Plesk customer for service {ServiceId} already exists.", context.Service.ServiceId);
        return PanelCreateResult.AlreadyExists(context.Username, subscription.Value?.Domain, connection.BaseUrl);
    }

    /// <summary>Works out why Plesk refused a subscription, in the host's terms.</summary>
    /// <param name="connection">The server.</param>
    /// <param name="package">The package the subscription was ordered on.</param>
    /// <param name="errorCode">The error code Plesk refused the subscription with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// DomainInvalid for the code Plesk gives a refused domain; PackageUnknown when Plesk positively holds no
    /// such plan; otherwise Other.
    /// </returns>
    private async Task<PanelRefusalReason> ExplainRefusedOrderAsync(PleskConnection connection, PanelPackage package,
        int? errorCode, CancellationToken ct)
    {
        if (errorCode == PleskErrorCodes.NameRefused)
        {
            return PanelRefusalReason.DomainInvalid;
        }

        var plan = await _api.FindPlanGuidAsync(connection, package.Name, ct);
        return plan.Outcome is PleskLookupOutcome.NotFound ? PanelRefusalReason.PackageUnknown : UnexplainedRefusal;
    }

    /// <summary>Disables or re-enables a customer, accepting one that is already as asked.</summary>
    /// <param name="connection">The server.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="suspended">Whether the customer is to be disabled.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Succeeded, AlreadyApplied when Plesk refused and the customer is already as asked, NotFound or
    /// Refused.
    /// </returns>
    private async Task<PanelActionResult> SetSuspendedAsync(PleskConnection connection, string login, bool suspended,
        CancellationToken ct)
    {
        if (await _api.SetCustomerSuspendedAsync(connection, login, suspended, ct))
        {
            Logger.LogInformation("Plesk account {User} suspended: {Suspended}.", login, suspended);
            return PanelActionResult.Done();
        }

        var customer = await FindCustomerAsync(connection, login, ct);
        if (customer is null)
        {
            return PanelActionResult.NotFound();
        }

        if (customer.IsSuspended == suspended)
        {
            Logger.LogInformation("Plesk account {User} was already suspended: {Suspended}.", login, suspended);
            return PanelActionResult.AlreadyDone();
        }

        return PanelActionResult.Refused(UnexplainedRefusal);
    }

    /// <summary>
    /// Runs an operation and answers a key Plesk refuses, by HTTP status or by an access error code, as an access
    /// refusal. It is the one place that reads that refusal, so every operation answers it the same way instead of failing
    /// like a call whose outcome is unknown.
    /// </summary>
    /// <typeparam name="T">The kind of result the operation answers.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <param name="refused">Builds the result of the operation for a refusal reason.</param>
    /// <returns>The operation's result, or the refusal with the reason <see cref="PanelRefusalReason.AccessDenied"/>.</returns>
    private async Task<T> RefuseWhenKeyRefusedAsync<T>(Func<Task<T>> operation, Func<PanelRefusalReason, T> refused)
    {
        try
        {
            return await operation();
        }
        catch (PleskApiException ex) when (ex.IsAuthenticationRefusal)
        {
            Logger.LogWarning(
                "Plesk refused the saved key (HTTP {HttpStatus}); the operation is refused as access denied.",
                ex.HttpStatus);
            return refused(PanelRefusalReason.AccessDenied);
        }
    }

    /// <summary>
    /// Resolves the connection for a server, and records the server when it cannot be addressed: no key, or a host name
    /// or port that makes no address. The one place the plugin finds a server not configured, so every operation says
    /// so alike.
    /// </summary>
    /// <param name="server">The server the host sent with the call.</param>
    /// <param name="connection">The connection, when the server can be addressed.</param>
    /// <returns><see langword="true"/> when <paramref name="connection"/> is set; otherwise nothing is sent.</returns>
    private bool TryConnect(PanelServerConnection server, [NotNullWhen(true)] out PleskConnection? connection)
    {
        connection = PleskConnections.From(server);
        if (connection is null)
        {
            Logger.LogWarning("Plesk server {ServerId} has no usable key or address; nothing was sent.",
                server.ServerId);
        }

        return connection is not null;
    }

    /// <summary>
    /// Tells an account that Plesk positively does not hold from one it refused to give a single sign-on for. Returns a
    /// <see cref="PanelSsoResult"/>; <see cref="ActionNotFoundOrRefusedAsync"/> is its twin for a
    /// <see cref="PanelActionResult"/>.
    /// </summary>
    /// <param name="connection">The server.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// NotFound when Plesk positively holds no such customer; otherwise Refused for an unexplained
    /// reason.
    /// </returns>
    private async Task<PanelSsoResult> SsoNotFoundOrRefusedAsync(PleskConnection connection, string login,
        CancellationToken ct)
    {
        return await FindCustomerAsync(connection, login, ct) is null
            ? PanelSsoResult.NotFound()
            : PanelSsoResult.Refused(UnexplainedRefusal);
    }

    /// <summary>
    /// Tells an account that Plesk positively does not hold from one it refused a change on. Returns a
    /// <see cref="PanelActionResult"/>; <see cref="SsoNotFoundOrRefusedAsync"/> is its twin for a
    /// <see cref="PanelSsoResult"/>.
    /// </summary>
    /// <param name="connection">The server.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// NotFound when Plesk positively holds no such customer; otherwise Refused for an unexplained
    /// reason.
    /// </returns>
    private async Task<PanelActionResult> ActionNotFoundOrRefusedAsync(PleskConnection connection, string login,
        CancellationToken ct)
    {
        return await FindCustomerAsync(connection, login, ct) is null
            ? PanelActionResult.NotFound()
            : PanelActionResult.Refused(UnexplainedRefusal);
    }

    /// <summary>
    /// Looks a customer up, treating anything but a positive answer as an operation that cannot be
    /// decided.
    /// </summary>
    /// <param name="connection">The server.</param>
    /// <param name="login">The customer's login.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The customer, or null when Plesk positively holds none.</returns>
    /// <exception cref="PleskApiException">Plesk's answer does not say whether the customer exists.</exception>
    private async Task<PleskCustomer?> FindCustomerAsync(PleskConnection connection, string login, CancellationToken ct)
    {
        var lookup = await _api.FindCustomerAsync(connection, login, ct);
        return lookup.Outcome is PleskLookupOutcome.Unknown ? throw PleskApiException.Undecided() : lookup.Value;
    }
}
