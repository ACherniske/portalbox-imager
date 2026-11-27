using System.Globalization;
using System.Text;
using PortalBoxImager.Core.Checks;

namespace PortalBoxImager.Core.Cards;

/// <summary>
/// One card check, as <see cref="CardScripts.CheckCard"/> reports it. <see cref="CardNumber"/> is
/// the decimal number the portal stores (<c>api.card_id</c>), <see cref="UidHex"/> the first 4 UID
/// bytes; both are null when no card was read, and both stay out of <see cref="ToString"/>: the
/// card number is the portal's credential. <see cref="Status"/> is the activation's HTTP status
/// (null: no answer, or test cards); <see cref="TimeoutMs"/> the time limit the server gave (0: none).
/// <see cref="SessionLeftOpen"/>: a session was started and ending it failed twice.
/// </summary>
public sealed record CardCheckResult(
    CardOutcome Outcome, bool Accepted, string? CardNumber, string? UidHex, int? Status, long? TimeoutMs, bool SessionLeftOpen)
{
    public const string Marker = "@@CARD ";

    private const string LeftOpenAdvice =
        "The portal may still show this card as using the equipment. End the session on the portal.";

    /// <summary>The one line the page shows for the outcome.</summary>
    public string Headline => Outcome switch
    {
        CardOutcome.Accepted => "Accepted",
        CardOutcome.Refused => "Refused",
        CardOutcome.BoxNotOnPortal => "This box isn't on the portal yet",
        CardOutcome.OutOfService => "Equipment is out of service",
        CardOutcome.ServerSaidNo => $"Server said no (code {Status})",
        CardOutcome.Unreachable => "Couldn't reach the server",
        CardOutcome.TestCards => "Test cards (no server)",
        CardOutcome.NoCard => "No card tapped",
        CardOutcome.ReaderOff => "Card reader is off on this box",
        CardOutcome.ReaderFailed => "Card reader didn't start",
        _ => throw new InvalidOperationException($"Unknown card outcome {Outcome}."),
    };

    /// <summary>The time limit, the test cards' answer, and what to do about a session left open; null for none.</summary>
    public string? Detail
    {
        get
        {
            var detail = Outcome switch
            {
                CardOutcome.Accepted => TimeoutMs is > 0 ? $"{TimeoutMs / 60_000} min time limit" : "No time limit",
                CardOutcome.TestCards => Accepted ? "Accepted" : "Refused",
                _ => null,
            };
            if (!SessionLeftOpen)
                return detail;
            return detail is null ? LeftOpenAdvice : $"{detail}. {LeftOpenAdvice}";
        }
    }

    /// <summary>Reads the first line that starts with <see cref="Marker"/>.</summary>
    /// <exception cref="ImagerException">No such line, or not in the script's form (the message never quotes it).</exception>
    public static CardCheckResult Parse(string replOutput)
    {
        var fields = BoxReply.Line(replOutput, Marker).Split(' ');
        if (fields is [var word])
        {
            var outcome = word switch
            {
                "none" => CardOutcome.NoCard,
                "off" => CardOutcome.ReaderOff,
                "fail" => CardOutcome.ReaderFailed,
                _ => throw BoxReply.Unexpected(),
            };
            return new CardCheckResult(outcome, false, null, null, null, null, false);
        }

        if (fields is not [var uid, var card, var accepted, var status, var timeout, var deactivated, var mock]
            || uid.Length == 0 || !uid.All(char.IsAsciiHexDigit)
            || card.Length == 0 || !card.All(char.IsAsciiDigit))
            throw BoxReply.Unexpected();

        var isAccepted = Flag(accepted);
        int? code = Number(status, int.Parse);
        long? limit = Number(timeout, long.Parse);
        bool? ended = deactivated == "-" ? null : Flag(deactivated);
        var isMock = Flag(mock);

        var result = isMock ? CardOutcome.TestCards
            : isAccepted ? CardOutcome.Accepted
            : code switch
            {
                null => CardOutcome.Unreachable,
                401 or 403 => CardOutcome.Refused,
                404 => CardOutcome.BoxNotOnPortal,
                409 => CardOutcome.OutOfService,
                _ => CardOutcome.ServerSaidNo,
            };
        return new CardCheckResult(result, isAccepted, card, uid, code, limit, ended == false);
    }

    /// <summary>
    /// The result when WiFi did not come up: whatever the real server seemed to say becomes
    /// <see cref="CardOutcome.Unreachable"/> (the card is kept); test cards, no card and the
    /// reader's own outcomes need no server and stay as they are.
    /// </summary>
    public static CardCheckResult WithoutWifi(CardCheckResult result) => result.Outcome switch
    {
        CardOutcome.TestCards or CardOutcome.NoCard or CardOutcome.ReaderOff or CardOutcome.ReaderFailed => result,
        _ => result with { Outcome = CardOutcome.Unreachable, Accepted = false, Status = null, TimeoutMs = null },
    };

    // A stray log of the record says what happened, never which card.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.InvariantCulture,
            $"Outcome = {Outcome}, Accepted = {Accepted}, Status = {Status}, TimeoutMs = {TimeoutMs}, SessionLeftOpen = {SessionLeftOpen}");
        return true;
    }

    private static bool Flag(string field) => field switch
    {
        "1" => true,
        "0" => false,
        _ => throw BoxReply.Unexpected(),
    };

    private static T? Number<T>(string field, Func<string, NumberStyles, IFormatProvider, T> parse)
        where T : struct
    {
        if (field == "-")
            return null;
        if (field.Length == 0 || !field.All(char.IsAsciiDigit))
            throw BoxReply.Unexpected();
        try
        {
            return parse(field, NumberStyles.None, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            throw BoxReply.Unexpected();
        }
    }
}
