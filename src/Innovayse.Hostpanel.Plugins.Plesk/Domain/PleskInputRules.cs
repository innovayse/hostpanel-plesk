namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The policy for what goes into a Plesk request. Every value except the key travels inside the XML 1.0 packet, and the
/// key alone travels in an HTTP header; a value is sent only when every character of it can be written where it
/// travels. That rules out control characters, lone surrogates and the two non-characters U+FFFE and U+FFFF. The packet
/// writer throws on any of them, and a request that throws while it is built would be reported as an unreachable server
/// and retried forever, so such a value is refused before anything is built or sent. Beyond that Plesk's own naming
/// rules apply and the plugin does not repeat them.
/// </summary>
public static class PleskInputRules
{
    /// <summary>
    /// The first non-character at the end of the Basic Multilingual Plane, which XML 1.0 does not
    /// allow.
    /// </summary>
    private const char NonCharacterFffe = '\uFFFE';

    /// <summary>
    /// The second non-character at the end of the Basic Multilingual Plane, which XML 1.0 does not
    /// allow.
    /// </summary>
    private const char NonCharacterFfff = '\uFFFF';

    /// <summary>Tells whether a value may be sent to Plesk.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// <see langword="false"/> when the value holds a control character, a lone surrogate, U+FFFE or
    /// U+FFFF.
    /// </returns>
    public static bool IsSendable(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsControl(character) || character is NonCharacterFffe or NonCharacterFfff)
            {
                return false;
            }

            if (char.IsHighSurrogate(character))
            {
                // A high surrogate is valid only when a low one follows; the pair is then read as one character.
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return false;
                }

                index++;
            }
            else if (char.IsLowSurrogate(character))
            {
                return false;
            }
        }

        return true;
    }
}
