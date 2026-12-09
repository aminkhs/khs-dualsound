using KhsDualSound.App.Audio;
using Xunit;

namespace KhsDualSound.Tests;

public class OutputMappingTests
{
    [Fact]
    public void MapStereoToChannels_Mono_SumsAndHalvesLeftRight()
    {
        float[] stereo = [0.8f, 0.2f, -0.6f, 0.2f];
        float[] dest = new float[2];

        OutputPipeline.MapStereoToChannels(stereo, dest, outputChannels: 1);

        Assert.Equal(0.5f, dest[0], 4);
        Assert.Equal(-0.2f, dest[1], 4);
    }

    [Fact]
    public void MapStereoToChannels_Stereo_CopiesDirectly()
    {
        float[] stereo = [0.4f, -0.7f, 0.1f, 0.9f];
        float[] dest = new float[4];

        OutputPipeline.MapStereoToChannels(stereo, dest, outputChannels: 2);

        Assert.Equal(stereo, dest);
    }

    [Fact]
    public void MapStereoToChannels_Surround6Ch_PlacesFrontLRAndZerosOthers()
    {
        float[] stereo = [0.25f, -0.5f, 0.6f, 0.75f];
        float[] dest = new float[12];

        OutputPipeline.MapStereoToChannels(stereo, dest, outputChannels: 6);

        Assert.Equal(0.25f, dest[0]);
        Assert.Equal(-0.5f, dest[1]);
        Assert.Equal(0f, dest[2]);
        Assert.Equal(0f, dest[5]);

        Assert.Equal(0.6f, dest[6]);
        Assert.Equal(0.75f, dest[7]);
        Assert.Equal(0f, dest[8]);
        Assert.Equal(0f, dest[11]);
    }
}
