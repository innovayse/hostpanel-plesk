using System.Text;
using Hostpanel.Sdk.Plugins.Diagnostics;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>What creating a customer needs.</summary>
/// <param name="Login">The customer's login, which is the service's provisioning reference.</param>
/// <param name="Password">The customer's panel password; never logged.</param>
/// <param name="DisplayName">The customer's personal name, so Plesk shows the client and not the login.</param>
/// <param name="Email">The client's address, so Plesk notices and password resets reach the client; null when the
/// host knows none or Plesk cannot carry it. Personal data, never logged.</param>
public sealed record PleskNewCustomer(string Login, string Password, string DisplayName, string? Email)
{
    /// <summary>
    /// Prints the record without its secret and personal members, so the generated <c>ToString</c> never reveals
    /// them.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Login = ").Append(Login);
        builder.Append(", Password = ").Append(SecretMask.Text);
        builder.Append(", DisplayName = ").Append(SecretMask.Text);
        builder.Append(", Email = ").Append(SecretMask.Text);
        return true;
    }
}
