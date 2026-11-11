namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The plugin does not know what happened on the Plesk server: it could not be reached, answered with an HTTP error,
/// answered something that is not a Plesk reply, or answered in a way that does not settle the question. The host
/// treats the operation as unfinished and retries it. The message is a fixed sentence: Plesk's own text and the request
/// body are left out because either may carry a login, a domain, an address or a credential.
/// </summary>
public sealed class PleskApiException : Exception
{
    /// <summary>The HTTP status Plesk answers an unauthenticated request with.</summary>
    private const int UnauthorizedStatus = 401;

    /// <summary>The HTTP status Plesk answers a request its key may not make with.</summary>
    private const int ForbiddenStatus = 403;

    /// <summary>Initializes a new instance of the <see cref="PleskApiException"/> class.</summary>
    /// <param name="message">A fixed sentence that carries no panel text.</param>
    /// <param name="httpStatus">The HTTP status Plesk answered with, or null when there was no HTTP error.</param>
    private PleskApiException(string message, int? httpStatus)
        : base(message)
    {
        HttpStatus = httpStatus;
    }

    /// <summary>Gets the HTTP status Plesk answered with, or null when there was no answer or it was not an HTTP
    /// error.</summary>
    public int? HttpStatus { get; }

    /// <summary>Gets a value indicating whether Plesk refused the key at the HTTP level.</summary>
    public bool IsAuthenticationRefusal => HttpStatus is UnauthorizedStatus or ForbiddenStatus;

    /// <summary>Builds the exception for a request that got no answer: refused connection, timeout or a guarded
    /// address.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException Unreachable()
    {
        return new PleskApiException("The Plesk server could not be reached.", null);
    }

    /// <summary>Builds the exception for an HTTP error status.</summary>
    /// <param name="httpStatus">The status Plesk answered with.</param>
    /// <returns>The exception.</returns>
    public static PleskApiException Status(int httpStatus)
    {
        return new PleskApiException($"The Plesk server answered HTTP {httpStatus}.", httpStatus);
    }

    /// <summary>Builds the exception for a body that is not a reply of the Plesk XML API.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException NotAReply()
    {
        return new PleskApiException("The Plesk server answered something that is not a Plesk XML API reply.", null);
    }

    /// <summary>Builds the exception for a reply longer than the size the client is willing to hold.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException TooLarge()
    {
        return new PleskApiException("The Plesk server answered more than the size cap allows.", null);
    }

    /// <summary>Builds the exception for an answer that leaves the state of the account unknown.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException Undecided()
    {
        return new PleskApiException("The answer of the Plesk server did not settle the state of the account.", null);
    }
}
