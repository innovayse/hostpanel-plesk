namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The answer to a write whose refusal the plugin has to explain: whether Plesk accepted it, and its error
/// code when it did not.
/// </summary>
/// <param name="IsSuccess">Whether Plesk answered the operation with status <c>ok</c>.</param>
/// <param name="ErrorCode">Plesk's error code when it refused the operation; null on success.</param>
public sealed record PleskCommandResult(bool IsSuccess, int? ErrorCode);
