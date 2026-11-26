namespace PortalBoxImager.Core.Runs;

/// <summary>The steps of setting up a new box.</summary>
public static class NewBoxPlan
{
    /// <summary>Download, Erase (only when ticked), Install Firmware, Load App, Write Settings (all of them), Check Startup.</summary>
    public static IReadOnlyList<IRunStep> Steps(RunOptions o)
    {
        var steps = new List<IRunStep> { new DownloadStep() };
        if (o.Erase)
            steps.Add(new EraseStep());
        steps.Add(new InstallFirmwareStep());
        steps.Add(new LoadAppStep());
        steps.Add(new WriteSettingsStep(site: true, hardware: true));
        steps.Add(new CheckStartupStep());
        return steps.AsReadOnly();
    }
}
