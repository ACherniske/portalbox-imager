namespace PortalBoxImager.Core.Settings;

/// <summary>
/// The GPIOs of the ESP32-S3-DevKitC-1, the board in every Portal Box. Its headers carry GPIO 0–21
/// and 35–48; 22–25 do not exist on the chip and 26–34 go to the module's flash and memory.
/// </summary>
public static class BoardPins
{
    public const string Range = "0–21 or 35–48";

    public static bool IsOnHeader(long gpio) => gpio is >= 0 and <= 21 or >= 35 and <= 48;

    /// <summary>What else on the board uses <paramref name="gpio"/>, or null.</summary>
    public static string? NoteFor(long gpio) => gpio switch
    {
        43 or 44 => "The imager's UART connector uses it.",
        19 or 20 => "The USB connector uses it.",
        _ => null,
    };
}
