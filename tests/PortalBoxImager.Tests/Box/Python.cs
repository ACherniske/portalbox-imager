using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using PortalBoxImager.Core.Box;

namespace PortalBoxImager.Tests.Box;

/// <summary>
/// Runs CPython through the <c>py -3</c> launcher. Tests that need it call
/// <see cref="SkipIfMissing"/> first, so a machine without Python skips them.
/// </summary>
internal static class Python
{
    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            return Run(["-c", "pass"], []).ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    });

    public static void SkipIfMissing()
    {
        if (!Available.Value)
            Assert.Skip("py -3 is not on PATH.");
    }

    public static PyRun Run(IEnumerable<string> args, byte[] stdin)
    {
        var psi = new ProcessStartInfo("py")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in (string[])["-3", "-I", "-B", .. args])
            psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        p.StandardInput.BaseStream.Write(stdin);
        p.StandardInput.Close();
        p.WaitForExit();
        return new PyRun(p.ExitCode, stdout.Result, stderr.Result);
    }

    /// <summary>Runs the commands in order, in one namespace, against <paramref name="root"/> as the box's flash.</summary>
    public static PyRun RunBox(string root, IEnumerable<BoxCommand> commands, int mpy = 0x2006)
    {
        var harness = Path.Combine(AppContext.BaseDirectory, "Fixtures", "pybox", "pybox.py");
        var scripts = string.Join('\x04', commands.Select(c => c.Code));
        return Run([harness, root, mpy.ToString(CultureInfo.InvariantCulture)], Encoding.UTF8.GetBytes(scripts));
    }

    public static PyRun RunBox(string root, params BoxCommand[] commands) => RunBox(root, commands.AsEnumerable());
}
