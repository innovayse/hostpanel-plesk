namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>One request the stand-in Plesk server received.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The absolute path and query.</param>
/// <param name="Authority">The host and port the request was addressed to.</param>
/// <param name="Body">The request body as text.</param>
/// <param name="Key">The <c>KEY</c> header value, or null when none was sent.</param>
public sealed record RecordedRequest(HttpMethod Method, string Path, string Authority, string Body, string? Key);
