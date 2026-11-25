namespace PortalBoxImager.Core.Profiles;

/// <summary>The user's saved hardware builds, one JSON file each under <see cref="AppPaths.Hardware"/>.</summary>
public sealed class HardwareStore(AppPaths paths)
{
    /// <summary>All saved builds, sorted by name.</summary>
    public IReadOnlyList<HardwareProfile> List() =>
        ProfileFiles.ReadAll(paths.Hardware, "hardware", (o, id) => HardwareJson.Read(o, id))
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();

    public void Save(HardwareProfile hardware) =>
        ProfileFiles.Save(paths.Hardware, hardware.Id, "hardware", HardwareJson.Write(hardware, withId: true));

    public void Delete(string id) => ProfileFiles.Delete(paths.Hardware, id, "hardware");
}
