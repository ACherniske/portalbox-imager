using System.Text;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// Over-the-air updates for a site's boxes. <see cref="Repository"/> is <c>owner/name</c>;
/// an empty <see cref="Token"/> means none (a public repository); <see cref="Ignore"/> lists
/// device paths an update must leave alone.
/// </summary>
public sealed record OtaSettings(bool Enabled, string Repository, string Token, IReadOnlyList<string> Ignore)
{
    // The record's text form goes into logs and messages: never the token.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Enabled = {Enabled}, Repository = {Repository}, Token = ***, Ignore = [{string.Join(", ", Ignore)}]");
        return true;
    }
}
