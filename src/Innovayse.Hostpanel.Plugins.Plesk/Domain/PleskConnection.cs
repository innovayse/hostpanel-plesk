using System.Text;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>Where and how the plugin reaches one Plesk server.</summary>
/// <param name="BaseUrl">
/// Base URL of the server, scheme and port included and no trailing slash, e.g.
/// <c>https://plesk.example.com:8443</c>. Plesk answers the XML API and the panel on the same port.
/// </param>
/// <param name="ApiKey">The secret API key sent in the <c>KEY</c> header; never logged.</param>
public sealed record PleskConnection(string BaseUrl, string ApiKey)
{
    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals the
    /// key.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("BaseUrl = ").Append(BaseUrl);
        builder.Append(", ApiKey = ***");
        return true;
    }
}
