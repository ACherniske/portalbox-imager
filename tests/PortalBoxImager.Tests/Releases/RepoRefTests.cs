using PortalBoxImager.Core.Releases;

namespace PortalBoxImager.Tests.Releases;

public sealed class RepoRefTests
{
    [Fact]
    public void Default_IsTheFirmwareRepository()
    {
        Assert.Equal(("ACherniske", "portalbox-firmware"), (RepoRef.Default.Owner, RepoRef.Default.Name));
        Assert.Equal("ACherniske/portalbox-firmware", RepoRef.Default.ToString());
    }

    [Theory]
    [InlineData("ACherniske/portalbox-firmware", "ACherniske", "portalbox-firmware")]
    [InlineData("  a-b/c.d_e  ", "a-b", "c.d_e")]
    [InlineData("o/.github", "o", ".github")]
    [InlineData("x/y", "x", "y")]
    public void TryParse_Valid(string text, string owner, string name)
    {
        Assert.True(RepoRef.TryParse(text, out var repo));
        Assert.Equal(new RepoRef(owner, name), repo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("owner/")]
    [InlineData("/name")]
    [InlineData("a/b/c")]
    [InlineData("-owner/name")]
    [InlineData("own_er/name")]
    [InlineData("owner/na me")]
    [InlineData("owner/..")]
    [InlineData("owner/.")]
    [InlineData("..\\x/name")]
    [InlineData("owner/name\\..")]
    [InlineData("o\nx/name")]
    [InlineData("o/name\nx")]
    [InlineData("o/a:b")]
    public void TryParse_Invalid(string? text)
    {
        Assert.False(RepoRef.TryParse(text, out var repo));
        Assert.Null(repo);
    }

    [Fact]
    public void TryParse_LengthLimits()
    {
        Assert.True(RepoRef.TryParse(new string('a', 39) + "/" + new string('b', 100), out _));
        Assert.False(RepoRef.TryParse(new string('a', 40) + "/b", out _));
        Assert.False(RepoRef.TryParse("a/" + new string('b', 101), out _));
    }

    [Theory]
    [InlineData("..", "name")]
    [InlineData("owner", "..")]
    [InlineData("owner", "a/b")]
    [InlineData("", "name")]
    public void Constructor_RefusesUnsafeParts(string owner, string name) =>
        Assert.Throws<ArgumentException>(() => new RepoRef(owner, name));

    [Fact]
    public void Equality_ByValue() =>
        Assert.Equal(new RepoRef("o", "r"), new RepoRef("o", "r"));
}
