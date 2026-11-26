namespace PortalBoxImager.Core.Server;

/// <summary>What <see cref="ServerCheck.CheckAsync"/> found.</summary>
public enum ServerCheckResult
{
    /// <summary>The server answered and its chain ends at a root a box trusts.</summary>
    Ok,

    /// <summary>The server answered, but a box would refuse its certificate.</summary>
    WrongRoot,

    /// <summary>No HTTPS answer: no such host, nothing listening, a timeout or a failed handshake.</summary>
    Unreachable,

    /// <summary>The address is not an <c>https://</c> address; nothing was sent.</summary>
    NotHttps,
}
