namespace Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

/// <summary>What asking Plesk about one object established.</summary>
public enum PleskLookupOutcome
{
    /// <summary>The object exists; its details are available.</summary>
    Found = 1,

    /// <summary>Plesk answered and positively holds no such object.</summary>
    NotFound = 2,

    /// <summary>
    /// Plesk answered, but the answer cannot be used: a refusal other than "absent" or a shape the plugin does not
    /// know. Nothing is known about the object, so no caller may read this as "absent".
    /// </summary>
    Unknown = 3,
}
