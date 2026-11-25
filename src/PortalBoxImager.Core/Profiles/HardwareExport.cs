using System.Text;
using System.Text.Json.Nodes;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// A hardware build as a plain <c>.pbhw</c> file: <c>{"format":1,"name","pins":{},"settings":{}}</c>.
/// It holds no secrets, so it is not encrypted.
/// </summary>
public static class HardwareExport
{
    public static byte[] Write(HardwareProfile hardware) =>
        Encoding.UTF8.GetBytes(HardwareJson.Write(hardware, withId: false).ToJsonString());

    /// <summary>Reads an export as a new build with a fresh id.</summary>
    public static HardwareProfile Read(byte[] file)
    {
        try
        {
            return HardwareJson.Read(JsonRead.Object(JsonNode.Parse(file)), Guid.NewGuid().ToString("N"));
        }
        catch (Exception e) when (JsonRead.IsDamage(e))
        {
            throw new ImagerException("This hardware file is damaged or from a newer tool.", "Ask for a fresh export.", e);
        }
    }
}
