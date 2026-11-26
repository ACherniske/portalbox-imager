using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Server;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Profiles;
using PortalBoxImager.Tests.Runs;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

/// <summary>
/// A <see cref="MainViewModel"/> over a <see cref="RunHarness"/> (fake GitHub serving o/r, a box on
/// COM7) with stores in its temp folder and fake dialogs, clipboard and shell. <see cref="Steps"/>
/// replaces the real plans when set. The editors get <see cref="PcWifi"/> and a server check that
/// records each address and gives <see cref="ServerAnswer"/>.
/// </summary>
public sealed class AppHarness : IDisposable
{
    /// <summary>A site whose updates come from the fake GitHub's repository, with updates on.</summary>
    public static readonly SiteProfile Site =
        Samples.Personal with { Ota = Samples.Personal.Ota with { Repository = "o/r" } };

    public AppHarness()
    {
        Sites = new SiteStore(Run.Paths, new FakeProtector());
        Hardware = new HardwareStore(Run.Paths);
        Editors = new EditorServices(
            (url, _) =>
            {
                ServerChecks.Add(url);
                return Task.FromResult(ServerAnswer);
            },
            PcWifi);
    }

    public RunHarness Run { get; } = new();

    public SiteStore Sites { get; }

    public HardwareStore Hardware { get; }

    public FakeDialogService Dialogs { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeShell Shell { get; } = new();

    public FakePcWifi PcWifi { get; } = new();

    public List<string> ServerChecks { get; } = [];

    public (ServerCheckResult Result, string Detail) ServerAnswer { get; set; } = (ServerCheckResult.Ok, ServerCheck.OkDetail);

    public EditorServices Editors { get; }

    /// <summary>A folder for files a test exports or imports; deleted with the harness.</summary>
    public string Files { get; } = Directory.CreateTempSubdirectory("pbi-files-").FullName;

    /// <summary>The steps every run gets, and the options each run was planned with.</summary>
    public Func<RunOptions, IReadOnlyList<IRunStep>>? Steps { get; set; }

    public List<RunOptions> Planned { get; } = [];

    private readonly List<MainViewModel> created = [];

    public MainViewModel Create()
    {
        var vm = new MainViewModel(Sites, Hardware, Run.Services, Dialogs, Clipboard, Shell, Editors, Steps is null ? null : o =>
        {
            Planned.Add(o);
            return Steps(o);
        });
        created.Add(vm);
        return vm;
    }

    /// <summary>A view model after <see cref="MainViewModel.LoadAsync"/>, with <see cref="Site"/> saved.</summary>
    public async Task<MainViewModel> LoadedAsync(bool saveSite = true)
    {
        if (saveSite)
            Sites.Save(Site);
        var vm = Create();
        await vm.LoadAsync();
        return vm;
    }

    /// <summary>Closes each view model's run log (the folder cannot be deleted while one is open), then the run harness.</summary>
    public void Dispose()
    {
        foreach (var vm in created)
            vm.Dispose();
        Run.Dispose();
        Directory.Delete(Files, recursive: true);
    }
}
