namespace PortalBoxImager.Core.Cards;

/// <summary>What a card check found, as <see cref="CardCheckResult.Headline"/> says it.</summary>
public enum CardOutcome
{
    /// <summary>The server started a session (HTTP 200).</summary>
    Accepted,

    /// <summary>The server refused the card (401 or 403).</summary>
    Refused,

    /// <summary>The server does not know the box (404): says nothing about the card.</summary>
    BoxNotOnPortal,

    /// <summary>The equipment is out of service (409).</summary>
    OutOfService,

    /// <summary>Any other HTTP answer, or a 200 the box could not read.</summary>
    ServerSaidNo,

    /// <summary>No WiFi, no server address, or no answer.</summary>
    Unreachable,

    /// <summary>The box's server address is <c>""</c>: the firmware's built-in test cards answered.</summary>
    TestCards,

    /// <summary>No card was tapped before the wait ran out.</summary>
    NoCard,

    /// <summary><c>ENABLE_RFID</c> is 0 in the box's settings.</summary>
    ReaderOff,

    /// <summary>The reader is on in the settings but did not start.</summary>
    ReaderFailed,
}
