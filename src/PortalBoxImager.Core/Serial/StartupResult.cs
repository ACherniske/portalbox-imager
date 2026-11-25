namespace PortalBoxImager.Core.Serial;

/// <summary>What the server said when the box reported in (firmware <c>api.startup()</c>).</summary>
public enum StartupResult
{
    Ok,
    NotRegistered,
    OutOfService,

    /// <summary><c>error ...</c> or anything this version does not know.</summary>
    Error,
}
