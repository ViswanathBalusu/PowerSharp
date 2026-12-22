// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Testing;
using static PowerSharp.Tests.Media.Probing.ProbeFiles;

namespace PowerSharp.Tests.Media.Probing;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-080")]
[Requirement("FR-MED-081")]
public sealed class IsoBmffProbeTests
{
    private static MediaProbeInfo Probe(byte[] data)
    {
        return MediaProbe.Read(new MemoryStream(data));
    }

    private static readonly MediaProbeInfo s_expected = new()
    {
        Duration = TimeSpan.FromSeconds(5),
        VideoWidth = 640,
        VideoHeight = 360,
        FrameRate = 25,
        VideoCodec = "avc1",
        AudioCodec = "mp4a",
        AudioChannels = 2,
        AudioSampleRate = 44100,
    };

    [TestMethod]
    public void Probe_MovieBeforeData_GivesEverything()
    {
        Assert.AreEqual(s_expected, Probe(Join(FileType(), Movie(), Box("mdat", new byte[100]))));
    }

    [TestMethod]
    public void Probe_MovieAtTheEnd_SeeksOverTheData()
    {
        byte[] data = Join(FileType(), Box("mdat", new byte[6 * 1024 * 1024]), Movie());
        var source = new ProbeSource(new MemoryStream(data), CancellationToken.None);

        Assert.AreEqual(s_expected, IsoBmffProbe.Read(source));
        Assert.IsLessThan(4096, source.BytesRead);
    }

    [TestMethod]
    public void Probe_Truncated_IsPartialAtEveryLength()
    {
        byte[] data = Join(FileType(), Movie());

        for (int length = 0; length < data.Length; length++)
        {
            Assert.IsTrue(Probe(data[..length]).IsPartial, length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Probe_ManySmallBoxes_Stops()
    {
        byte[] data = Join([FileType(), .. Enumerable.Repeat(Box("free"), 20_000), Movie()]);

        MediaProbeInfo info = Probe(data);

        Assert.IsTrue(info.IsPartial);
        Assert.IsNull(info.Duration);
    }

    [TestMethod]
    public void MediaAsset_Probe_GivesTheDurationThatBoundsTheTrim()
    {
        using var presentation = Presentation.Create();
        MediaAsset asset = presentation.Media.Add(Join(FileType(), Movie()), "video/mp4");
        var frame = new VideoFrame(new EmbeddedMedia(asset));

        Assert.AreEqual(s_expected, asset.Probe);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Trim = new MediaTrim(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)));
    }
}
