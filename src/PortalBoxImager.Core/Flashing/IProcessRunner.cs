namespace PortalBoxImager.Core.Flashing;

/// <summary>Runs a program to completion.</summary>
public interface IProcessRunner
{
    /// <summary>
    /// Starts <paramref name="exe"/> with <paramref name="args"/> (each passed verbatim), calls
    /// <paramref name="onLine"/> for each non-empty piece of stdout and stderr split on <c>\r</c>
    /// and <c>\n</c> (one call at a time), and returns the exit code. Cancelling kills the whole
    /// process tree and throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<int> RunAsync(string exe, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct);
}
