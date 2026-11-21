namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The rule for the panel page a single sign-on link opens on. Only a path inside the panel is accepted, so nothing
/// the host sends can send the browser to another site: Plesk follows the address in the link, and a scheme, an
/// authority or a path that climbs out of the panel would be an open redirect.
/// </summary>
public static class PleskTargetPath
{
    /// <summary>The longest path accepted; far above any panel page, so only abuse reaches it.</summary>
    public const int MaxLength = 512;

    /// <summary>The separator of path segments.</summary>
    private const char Separator = '/';

    /// <summary>The segment that climbs one level up.</summary>
    private const string ParentSegment = "..";

    /// <summary>Tells whether a path may be sent to Plesk as the page to open.</summary>
    /// <param name="path">The path the host asked for.</param>
    /// <returns>
    /// <see langword="true"/> for a path of at most <see cref="MaxLength"/> characters that starts with one slash,
    /// carries no backslash, control character or <c>..</c> segment, and can be written into the request.
    /// </returns>
    public static bool IsValid(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length is 0 or > MaxLength || path[0] != Separator)
        {
            return false;
        }

        // A second slash makes the path an address with an authority ("//host"), not a page of this panel.
        if (path.Length > 1 && path[1] == Separator)
        {
            return false;
        }

        return !path.Contains('\\')
            && PleskInputRules.IsSendable(path)
            && !path.Split(Separator).Contains(ParentSegment);
    }
}
