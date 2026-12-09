using KhsDualSound.App;
using Xunit;

namespace KhsDualSound.Tests;

public class BridgeParsingTests
{
    [Fact]
    public void ParseWebMessage_ParsesDirectJsonObject()
    {
        string raw = "{\"id\":\"req-1\",\"action\":\"toggle\"}";
        var req = AppBridge.ParseWebMessage(raw);

        Assert.NotNull(req);
        Assert.Equal("req-1", req!.Id);
        Assert.Equal("toggle", req.Action);
    }

    [Fact]
    public void ParseWebMessage_ParsesDoubleEncodedJsonString()
    {
        string raw = "\"{\\\"id\\\":\\\"req-2\\\",\\\"action\\\":\\\"setVolume\\\",\\\"payload\\\":{\\\"channel\\\":\\\"A\\\",\\\"volume\\\":75}}\"";
        var req = AppBridge.ParseWebMessage(raw);

        Assert.NotNull(req);
        Assert.Equal("req-2", req!.Id);
        Assert.Equal("setVolume", req.Action);
        Assert.True(req.Payload.HasValue);
        Assert.Equal(75, req.Payload!.Value.GetProperty("volume").GetInt32());
    }

    [Fact]
    public void ParseWebMessage_ReturnsNullOnMalformedInput()
    {
        Assert.Null(AppBridge.ParseWebMessage(""));
        Assert.Null(AppBridge.ParseWebMessage("not valid json"));
        Assert.Null(AppBridge.ParseWebMessage("12345"));
    }
}
