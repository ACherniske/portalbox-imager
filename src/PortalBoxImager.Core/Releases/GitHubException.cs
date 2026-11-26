using System.Globalization;

namespace PortalBoxImager.Core.Releases;

/// <summary>A GitHub request that failed, with the sentence and next action staff see.</summary>
public sealed class GitHubException(
    GitHubFailure kind, string message, string nextAction, DateTimeOffset? resetAt = null, Exception? inner = null)
    : ImagerException(message, nextAction, inner)
{
    public GitHubFailure Kind { get; } = kind;

    /// <summary>When GitHub's rate limit resets; set only for <see cref="GitHubFailure.RateLimited"/> when GitHub said.</summary>
    public DateTimeOffset? ResetAt { get; } = resetAt;

    internal static GitHubException NotFound(RepoRef repo) => new(
        GitHubFailure.NotFound,
        $"GitHub has no repository {repo}, or it is private.",
        "Check the repository name and token in the location's Updates tab.");

    internal static GitHubException FileMissing(RepoRef repo, string path, string tag) => new(
        GitHubFailure.NotFound,
        $"{repo} has no {path} at {tag}.",
        "Pick another release, or check the repository name in the location's Updates tab.");

    internal static GitHubException ReleaseMissing(RepoRef repo, string tag) => new(
        GitHubFailure.NotFound,
        $"{repo} has no usable release {tag}.",
        "Pick another release from the Firmware list.");

    internal static GitHubException RateLimited(DateTimeOffset? resetAt) => new(
        GitHubFailure.RateLimited,
        resetAt is { } at
            ? $"GitHub asked us to wait until {at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)}."
            : "GitHub asked us to wait a few minutes.",
        "Try again after that time, or add a token to the location.",
        resetAt);

    internal static GitHubException Offline(Exception inner) => new(
        GitHubFailure.Offline,
        "Cannot reach GitHub.",
        "Check the internet connection; cached releases still work.",
        inner: inner);

    internal static GitHubException BadToken(Exception? inner = null) => new(
        GitHubFailure.Other,
        "GitHub refused the location's token.",
        "Check the token in the location's Updates tab.",
        inner: inner);

    internal static GitHubException Unreadable(Exception? inner = null) => new(
        GitHubFailure.Other,
        "GitHub sent a reply we could not read.",
        "Try again in a few minutes.",
        inner: inner);

    internal static GitHubException NotAsPublished(string file, string tag) => new(
        GitHubFailure.Other,
        $"The download of {file} for {tag} did not match what GitHub published.",
        "Try again; if it keeps failing, check the network connection.");

    internal static GitHubException Status(int code) => new(
        GitHubFailure.Other,
        $"GitHub answered with an error (HTTP {code}).",
        "Try again in a few minutes; cached releases still work.");
}
