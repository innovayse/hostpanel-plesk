using System.Xml.Linq;

namespace Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;

/// <summary>The outcome of one XML API operation that Plesk answered.</summary>
/// <param name="IsSuccess">Whether Plesk answered the operation with status <c>ok</c>.</param>
/// <param name="ErrorCode">Plesk's error code when it refused the operation; null on success.</param>
/// <param name="Result">The operation's <c>result</c> element on success; otherwise null.</param>
internal sealed record PleskReply(bool IsSuccess, int? ErrorCode, XElement? Result);
