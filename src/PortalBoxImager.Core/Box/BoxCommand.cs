using System.Text;

namespace PortalBoxImager.Core.Box;

/// <summary>
/// Python source to run on the box's REPL. <see cref="Secrets"/> are the raw secret values
/// inside <see cref="Code"/>; whoever logs the code registers them with the run log first.
/// </summary>
public sealed record BoxCommand(string Code, IReadOnlyList<string> Secrets)
{
    public BoxCommand(string code) : this(code, []) { }

    // The code can hold secrets; its text form says only how big it is.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Code = {Code.Length} characters, Secrets = {Secrets.Count}");
        return true;
    }
}
