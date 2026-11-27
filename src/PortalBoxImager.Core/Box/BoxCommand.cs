using System.Text;

namespace PortalBoxImager.Core.Box;

/// <summary>
/// Python source to run on the box's REPL. <see cref="Secrets"/> are the raw secret values
/// inside <see cref="Code"/>; whoever logs the code registers them with the run log first.
/// </summary>
public sealed record BoxCommand(string Code, IReadOnlyList<string> Secrets)
{
    public BoxCommand(string code) : this(code, []) { }

    /// <summary>
    /// What the run log shows instead of <see cref="Code"/>, or null to log the code itself.
    /// File chunks use it so the log does not grow by the whole app's base64 on every load.
    /// </summary>
    public string? LogText { get; init; }

    /// <summary>
    /// False keeps the box's reply out of the run log (card numbers and UIDs): the log gets its
    /// length only, and a Python error's text is masked. The reply itself is returned unchanged.
    /// </summary>
    public bool LogReply { get; init; } = true;

    // The code can hold secrets; its text form says only how big it is.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Code = {Code.Length} characters, Secrets = {Secrets.Count}");
        return true;
    }
}
