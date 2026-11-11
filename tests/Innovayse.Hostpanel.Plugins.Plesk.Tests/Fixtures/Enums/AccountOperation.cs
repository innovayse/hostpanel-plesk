namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures.Enums;

/// <summary>The operations on an existing account, so one theory can run the same check over each of them.</summary>
public enum AccountOperation
{
    /// <summary>Suspends the account.</summary>
    Suspend = 1,

    /// <summary>Re-activates the account.</summary>
    Unsuspend = 2,

    /// <summary>Removes the account.</summary>
    Terminate = 3,

    /// <summary>Moves the account to another package.</summary>
    ChangePackage = 4,

    /// <summary>Sets the account's password.</summary>
    ChangePassword = 5,

    /// <summary>Issues a single sign-on link.</summary>
    SingleSignOn = 6,
}
