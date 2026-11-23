using PortalBoxImager.Core;
using PortalBoxImager.Core.Deploy;

namespace PortalBoxImager.Tests.Deploy;

public class BoxInfoTests
{
    [Fact]
    public void Parse_ReadsFilesMpyVersion()
    {
        var info = BoxInfo.Parse("noise\r\n@@{\"files\":{\"recovery.py\":\"ab\",\"config/dev_mode\":\"cd\"},\"mpy\":11014,\"version\":\"v0.2.0\"}\r\n");
        Assert.Equal("6.3", info.MpyVersion);
        Assert.True(info.HasRecovery);
        Assert.True(info.DevMode);
        Assert.Equal("v0.2.0", info.Version);
        Assert.Equal(11014, info.MpyRaw);
        Assert.Equal("ab", info.Files["recovery.py"]);
        Assert.True(info.Has("config/dev_mode"));
        Assert.False(info.Has("main.py"));
    }

    [Fact]
    public void Parse_BlankBox_NoRecoveryNoDevMode()
    {
        var info = BoxInfo.Parse("@@{\"files\":{\"boot.py\":\"ab\"},\"mpy\":11014,\"version\":null}");
        Assert.False(info.HasRecovery);
        Assert.False(info.DevMode);
    }

    [Fact]
    public void Parse_NullVersion_IsNull()
    {
        var info = BoxInfo.Parse("@@{\"files\":{},\"mpy\":11014,\"version\":null}\n");
        Assert.Null(info.Version);
        Assert.Empty(info.Files);
    }

    [Fact]
    public void Parse_NoMarker_Throws()
    {
        var e = Assert.Throws<ImagerException>(() => BoxInfo.Parse("Traceback (most recent call last):\r\n>>> "));
        Assert.Equal("The box did not answer as expected.", e.Message);
        Assert.Equal("Press Try again.", e.NextAction);
    }

    [Theory]
    [InlineData("@@{not json")]
    [InlineData("@@[]")]
    [InlineData("@@{\"mpy\":11014,\"version\":null}")]
    [InlineData("@@{\"files\":{},\"version\":null}")]
    [InlineData("@@{\"files\":{\"a\":1},\"mpy\":11014,\"version\":null}")]
    [InlineData("@@{\"files\":{},\"mpy\":\"6.3\",\"version\":null}")]
    [InlineData("@@{\"files\":{},\"mpy\":11014,\"version\":5}")]
    public void Parse_MalformedListing_Throws(string output)
    {
        var e = Assert.Throws<ImagerException>(() => BoxInfo.Parse(output));
        Assert.Equal("The box did not answer as expected.", e.Message);
    }

    [Fact]
    public void Parse_MarkerOnlyAtLineStart()
    {
        // "@@" echoed mid-line (e.g. the command itself in the REPL echo) is not the listing.
        var info = BoxInfo.Parse(">>> print('@@' + x)\r\n@@{\"files\":{},\"mpy\":11014,\"version\":\"v1\"}\r\n");
        Assert.Equal("v1", info.Version);
    }
}
