namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The plugin does not know what happened on the Plesk server: it could not be reached, answered with an HTTP error,
/// answered something that is not a Plesk reply, or answered in a way that does not settle the question. The host
/// treats the operation as unfinished and retries it. The message is a fixed sentence: Plesk's own text and the request
/// body are left out because either may carry a login, a domain, an address or a credential.
/// </summary>
public sealed class PleskApiException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PleskApiException"/> class.</summary>
    /// <param name="message">A fixed sentence that carries no panel text.</param>
    /// <param name="httpStatus">The HTTP status Plesk answered with, or null when there was no HTTP error.</param>
    /// <param name="isAuthenticationRefusal">Whether Plesk refused the key at the HTTP level.</param>
    private PleskApiException(string message, int? httpStatus, bool isAuthenticationRefusal)
        : base(message)
    {
        HttpStatus = httpStatus;
        IsAuthenticationRefusal = isAuthenticationRefusal;
    }

    /// <summary>
    /// Gets the HTTP status Plesk answered with, or null when there was no answer or it was not an HTTP
    /// error.
    /// </summary>
    public int? HttpStatus { get; }

    /// <summary>
    /// Gets a value indicating whether Plesk refused the key at the HTTP level. The client that reads the status
    /// decides it; the Domain knows no HTTP status.
    /// </summary>
    public bool IsAuthenticationRefusal { get; }

    /// <summary>
    /// Builds the exception for a request that got no answer: refused connection, timeout or a guarded
    /// address.
    /// </summary>
    /// <returns>The exception.</returns>
    public static PleskApiException Unreachable()
    {
        return new PleskApiException("The Plesk server could not be reached.", null, false);
    }

    /// <summary>Builds the exception for an HTTP error status.</summary>
    /// <param name="httpStatus">The status Plesk answered with.</param>
    /// <param name="isAuthenticationRefusal">Whether the status says Plesk refused the key.</param>
    /// <returns>The exception.</returns>
    public static PleskApiException Status(int httpStatus, bool isAuthenticationRefusal)
    {
        return new PleskApiException($"The Plesk server answered HTTP {httpStatus}.", httpStatus,
            isAuthenticationRefusal);
    }

    /// <summary>Builds the exception for a reply whose error code says the saved key may not do what was asked.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException KeyRefused()
    {
        return new PleskApiException("The Plesk server refused the saved key.", null, true);
    }

    /// <summary>Builds the exception for a body that is not a reply of the Plesk XML API.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException NotAReply()
    {
        return new PleskApiException("The Plesk server answered something that is not a Plesk XML API reply.", null,
            false);
    }

    /// <summary>Builds the exception for a reply longer than the size the client is willing to hold.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException TooLarge()
    {
        return new PleskApiException("The Plesk server answered more than the size cap allows.", null, false);
    }

    /// <summary>Builds the exception for an answer that leaves the state of the account unknown.</summary>
    /// <returns>The exception.</returns>
    public static PleskApiException Undecided()
    {
        return new PleskApiException("The answer of the Plesk server did not settle the state of the account.", null,
            false);
    }
}
