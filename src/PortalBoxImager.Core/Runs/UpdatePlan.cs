namespace PortalBoxImager.Core.Runs;

/// <summary>The steps of updating a box already in service: only what staff ticked changes.</summary>
public static class UpdatePlan
{
    /// <summary>
    /// Download, Reach Box, Install Firmware (only when ticked; never erases, then checks the
    /// box runs it), Load App (only when ticked), Write Settings (site and hardware as ticked; missing
    /// pins and settings always; dev mode as decided), Check Startup.
    /// </summary>
    public static IReadOnlyList<IRunStep> Steps(RunOptions o)
    {
        var steps = new List<IRunStep> { new DownloadStep(), new ReachBoxStep() };
        if (o.ReinstallFirmware)
            steps.Add(new InstallFirmwareStep(checkBox: true));
        if (o.LoadApp)
            steps.Add(new LoadAppStep());
        steps.Add(new WriteSettingsStep(site: o.ReplaceSite, hardware: o.ReplaceHardware));
        steps.Add(new CheckStartupStep());
        return steps.AsReadOnly();
    }
}
