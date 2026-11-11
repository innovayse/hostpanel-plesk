namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// What the plugin refuses to put into a Plesk request. The XML API cannot carry a control character in a value (the packet
/// is not well formed XML), and an HTTP header cannot carry one either, so such a value is refused before anything is built
/// or sent. Beyond that Plesk's own naming rules apply and the plugin does not repeat them.
/// </summary>
public static class PleskInputRules
{
    /// <summary>Tells whether a value holds a control character: a character below space, DEL, or a C1 control.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value cannot be sent to Plesk.</returns>
    public static bool HasControlCharacter(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Any(char.IsControl);
    }
}
