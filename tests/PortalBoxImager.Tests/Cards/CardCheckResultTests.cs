using PortalBoxImager.Core;
using PortalBoxImager.Core.Cards;

namespace PortalBoxImager.Tests.Cards;

public class CardCheckResultTests
{
    private const string Advice = "The portal may still show this card as using the equipment. End the session on the portal.";

    // @@CARD <uid> <card> <accepted> <status|-> <timeout ms|-> <deactivated 1|0|-> <mock>
    [Theory]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1 0", CardOutcome.Accepted, "Accepted", "60 min time limit")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 60000 1 0", CardOutcome.Accepted, "Accepted", "1 min time limit")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 0 1 0", CardOutcome.Accepted, "Accepted", "No time limit")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 - 1 0", CardOutcome.Accepted, "Accepted", "No time limit")]
    [InlineData("@@CARD 23BE9603 599692803 0 401 - - 0", CardOutcome.Refused, "Refused", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 403 - - 0", CardOutcome.Refused, "Refused", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 404 - - 0", CardOutcome.BoxNotOnPortal, "This box isn't on the portal yet", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 409 - - 0", CardOutcome.OutOfService, "Equipment is out of service", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 500 - - 0", CardOutcome.ServerSaidNo, "Server said no (code 500)", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 200 - 1 0", CardOutcome.ServerSaidNo, "Server said no (code 200)", null)]
    [InlineData("@@CARD 23BE9603 599692803 0 - - - 0", CardOutcome.Unreachable, "Couldn't reach the server", null)]
    [InlineData("@@CARD 23BE9603 599692803 1 - - 1 1", CardOutcome.TestCards, "Test cards (no server)", "Accepted")]
    [InlineData("@@CARD 83EE8F03 2213449475 0 - - - 1", CardOutcome.TestCards, "Test cards (no server)", "Refused")]
    [InlineData("@@CARD none", CardOutcome.NoCard, "No card tapped", null)]
    [InlineData("@@CARD off", CardOutcome.ReaderOff, "Card reader is off on this box", null)]
    [InlineData("@@CARD fail", CardOutcome.ReaderFailed, "Card reader didn't start", null)]
    public void Parse_MapsEveryOutcome(string line, CardOutcome outcome, string headline, string? detail)
    {
        var r = CardCheckResult.Parse("[RFID] Initialized MFRC522\r\n" + line + "\r\n");

        Assert.Equal((outcome, headline, detail), (r.Outcome, r.Headline, r.Detail));
        Assert.False(r.SessionLeftOpen);
    }

    [Fact]
    public void Parse_KeepsTheCardAndTheServerAnswer() =>
        Assert.Equal(
            new CardCheckResult(CardOutcome.Accepted, true, "599692803", "23BE9603", 200, 3_600_000, false),
            CardCheckResult.Parse("@@CARD 23BE9603 599692803 1 200 3600000 1 0"));

    [Theory]
    [InlineData("@@CARD none")]
    [InlineData("@@CARD off")]
    [InlineData("@@CARD fail")]
    public void Parse_NoCard_HasNoNumber(string line)
    {
        var r = CardCheckResult.Parse(line);

        Assert.Equal((false, null, null, null, null), (r.Accepted, r.CardNumber, r.UidHex, r.Status, r.TimeoutMs));
    }

    [Fact]
    public void Mock_IsTestCards()
    {
        var r = CardCheckResult.Parse("@@CARD 23BE9603 599692803 1 - - 1 1");

        Assert.Equal((CardOutcome.TestCards, true, "599692803", (int?)null), (r.Outcome, r.Accepted, r.CardNumber, r.Status));
    }

    [Fact]
    public void DeactivateFailed_SessionLeftOpen_WithAdvice()
    {
        var r = CardCheckResult.Parse("@@CARD 23BE9603 599692803 1 200 3600000 0 0");

        Assert.True(r.SessionLeftOpen);
        Assert.Equal(CardOutcome.Accepted, r.Outcome);
        Assert.Equal("60 min time limit. " + Advice, r.Detail);
    }

    // A 200 with a body the box can't read: the box refuses, but the portal may have started a session.
    [Fact]
    public void Status200NotAccepted_DeactivateFailed_OnlyTheAdvice()
    {
        var r = CardCheckResult.Parse("@@CARD 23BE9603 599692803 0 200 - 0 0");

        Assert.Equal((CardOutcome.ServerSaidNo, true, Advice), (r.Outcome, r.SessionLeftOpen, r.Detail));
    }

    [Fact]
    public void Record_ToString_HasNoCardNumber()
    {
        var text = CardCheckResult.Parse("@@CARD 23BE9603 599692803 1 200 3600000 0 0").ToString();

        Assert.DoesNotContain("599692803", text);
        Assert.DoesNotContain("23BE9603", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Accepted", text);
        Assert.Contains("SessionLeftOpen = True", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("@@CARD")]
    [InlineData("@@CARD ")]
    [InlineData("@@CARD maybe")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1 0 9")]
    [InlineData("@@CARD 23BE96Z3 599692803 1 200 3600000 1 0")]
    [InlineData("@@CARD 23BE9603 59969280x 1 200 3600000 1 0")]
    [InlineData("@@CARD 23BE9603 599692803 2 200 3600000 1 0")]
    [InlineData("@@CARD 23BE9603 599692803 1 abc 3600000 1 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 99999999999 - - 0")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 -60000 1 0")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 x 0")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1 -")]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1 0 ")]
    public void Parse_Unexpected_Throws_WithoutTheReply(string output)
    {
        var e = Assert.Throws<ImagerException>(() => CardCheckResult.Parse(output));

        Assert.Equal(("The box did not answer as expected.", "Press Try Again."), (e.Message, e.NextAction));
        Assert.Null(e.InnerException);
    }

    [Theory]
    [InlineData("@@CARD 23BE9603 599692803 1 200 3600000 1 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 401 - - 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 404 - - 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 409 - - 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 500 - - 0")]
    [InlineData("@@CARD 23BE9603 599692803 0 - - - 0")]
    public void WithoutWifi_ServerResult_IsUnreachable_CardKept(string line)
    {
        var r = CardCheckResult.WithoutWifi(CardCheckResult.Parse(line));

        Assert.Equal(
            new CardCheckResult(CardOutcome.Unreachable, false, "599692803", "23BE9603", null, null, false), r);
        Assert.Equal(("Couldn't reach the server", (string?)null), (r.Headline, r.Detail));
    }

    [Fact]
    public void WithoutWifi_SessionLeftOpen_KeepsTheAdvice()
    {
        var r = CardCheckResult.WithoutWifi(CardCheckResult.Parse("@@CARD 23BE9603 599692803 1 200 3600000 0 0"));

        Assert.Equal((CardOutcome.Unreachable, true, Advice), (r.Outcome, r.SessionLeftOpen, r.Detail));
    }

    [Theory]
    [InlineData("@@CARD 23BE9603 599692803 1 - - 1 1")]
    [InlineData("@@CARD none")]
    [InlineData("@@CARD off")]
    [InlineData("@@CARD fail")]
    public void WithoutWifi_NotFromTheServer_Unchanged(string line)
    {
        var r = CardCheckResult.Parse(line);

        Assert.Equal(r, CardCheckResult.WithoutWifi(r));
    }
}
