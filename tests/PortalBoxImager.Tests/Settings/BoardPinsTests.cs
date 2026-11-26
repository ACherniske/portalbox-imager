using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Tests.Settings;

public sealed class BoardPinsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    [InlineData(35)]
    [InlineData(48)]
    public void OnTheHeader(long gpio) => Assert.True(BoardPins.IsOnHeader(gpio));

    [Theory]
    [InlineData(-1)]
    [InlineData(22)]
    [InlineData(26)]
    [InlineData(34)]
    [InlineData(49)]
    public void NotOnTheHeader(long gpio) => Assert.False(BoardPins.IsOnHeader(gpio));

    [Theory]
    [InlineData(43, "The imager's UART connector uses it.")]
    [InlineData(44, "The imager's UART connector uses it.")]
    [InlineData(19, "The USB connector uses it.")]
    [InlineData(20, "The USB connector uses it.")]
    public void SharedWithAConnector_HasANote(long gpio, string note) => Assert.Equal(note, BoardPins.NoteFor(gpio));

    [Theory]
    [InlineData(18)]
    [InlineData(38)]
    [InlineData(42)]
    public void OrdinaryPin_NoNote(long gpio) => Assert.Null(BoardPins.NoteFor(gpio));
}
