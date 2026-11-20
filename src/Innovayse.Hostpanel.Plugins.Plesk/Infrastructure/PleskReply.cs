using System.Xml.Linq;

namespace Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;

/// <summary>The outcome of one XML API operation that Plesk answered.</summary>
/// <param name="IsSuccess">Whether Plesk answered every result of the operation with status <c>ok</c>.</param>
/// <param name="ErrorCode">Plesk's error code when it refused the operation; null on success.</param>
/// <param name="Results">
/// The operation's <c>result</c> elements on success, in the order Plesk sent them: a read that selects several objects
/// (every subscription of an owner, or of the server) answers one result for each. Empty on a refusal.
/// </param>
internal sealed record PleskReply(bool IsSuccess, int? ErrorCode, IReadOnlyList<XElement> Results)
{
    /// <summary>Gets the first result of a successful reply, which is the only one of an operation on one object.</summary>
    public XElement? Result => Results.Count > 0 ? Results[0] : null;
}
