namespace PortalBoxImager.Tests.Flashing;

/// <summary>The bench captures under <c>Fixtures/esptool</c>, split as <c>ProcessRunner</c> splits output.</summary>
public static class EsptoolCapture
{
    public static IReadOnlyList<string> Lines(string name) =>
        Fixture.Text("esptool", name + ".txt").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
}
