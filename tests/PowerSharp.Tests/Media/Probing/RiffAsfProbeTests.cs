// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Testing;
using static PowerSharp.Tests.Media.Probing.ProbeFiles;

namespace PowerSharp.Tests.Media.Probing;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-080")]
public sealed class RiffAsfProbeTests
{
    private static MediaProbeInfo Probe(byte[] data)
    {
        return MediaProbe.Read(new MemoryStream(data));
    }

    [TestMethod]
    public void Probe_Wave_GivesDurationFromTheDataSize()
    {
        byte[] data = Riff("WAVE", Chunk("JUNK", new byte[3]), Chunk("fmt ", WaveFormat(1, 2, 8000, 32000)), Chunk("data", new byte[64000]));

        Assert.AreEqual(new MediaProbeInfo { Duration = TimeSpan.FromSeconds(2), AudioChannels = 2, AudioSampleRate = 8000, AudioCodec = "0x0001" }, Probe(data));
        Assert.IsTrue(Probe(data[..1000]).IsPartial);
        Assert.IsTrue(Probe(data[..20]).IsPartial);
    }

    [TestMethod]
    public void Probe_Avi_GivesSizeRateAndCodecs()
    {
        byte[] avih = Chunk("avih", U32(40_000), new byte[12], U32(50), new byte[12], U32(320), U32(240), new byte[16]);
        byte[] video = Chunk("LIST", Ascii("strl"), Chunk("strh", Ascii("vids"), Ascii("cvid"), new byte[12], U32(1), U32(25), new byte[28]), Chunk("strf", U32(40), U32(320), U32(240), U16(1), U16(24), Ascii("MJPG"), new byte[20]));
        byte[] audio = Chunk("LIST", Ascii("strl"), Chunk("strh", Ascii("auds"), new byte[52]), Chunk("strf", WaveFormat(0x55, 1, 22050, 4000)));
        byte[] data = Riff("AVI ", Chunk("LIST", Ascii("hdrl"), avih, video, audio), Chunk("LIST", Ascii("movi"), new byte[10]));

        Assert.AreEqual(
            new MediaProbeInfo
            {
                Duration = TimeSpan.FromSeconds(2),
                VideoWidth = 320,
                VideoHeight = 240,
                FrameRate = 25,
                VideoCodec = "MJPG",
                AudioCodec = "0x0055",
                AudioChannels = 1,
                AudioSampleRate = 22050,
            },
            Probe(data));
    }

    [TestMethod]
    public void Probe_Asf_SubtractsThePrerollAndReadsTheStreams()
    {
        byte[] file = AsfObject(new Guid("8CABDCA1-A947-11CF-8EE4-00C00C205365"), new byte[40], U64(80_000_000), U64(0), U64(3000), U32(2), new byte[12]);
        byte[] audio = AsfObject(
            new Guid("B7DC0791-A9B7-11CF-8EE6-00C00C205365"), new Guid("F8699E40-5B4D-11CF-A8FD-00805F5C442B").ToByteArray(), new byte[38], WaveFormat(0x161, 2, 48000, 16000));
        byte[] video = AsfObject(
            new Guid("B7DC0791-A9B7-11CF-8EE6-00C00C205365"), new Guid("BC19EFC0-5B4D-11CF-A8FD-00805F5C442B").ToByteArray(), new byte[38], U32(1280), U32(720), [2], U16(40), U32(40), U32(1280), U32(720), U16(1), U16(24), Ascii("WMV3"), new byte[20]);
        byte[] body = Join(file, audio, video);
        byte[] data = Join(new Guid("75B22630-668E-11CF-A6D9-00AA0062CE6C").ToByteArray(), U64(body.Length + 30), U32(3), [1, 2], body);

        Assert.AreEqual(
            new MediaProbeInfo
            {
                Duration = TimeSpan.FromSeconds(5),
                VideoWidth = 1280,
                VideoHeight = 720,
                VideoCodec = "WMV3",
                AudioCodec = "0x0161",
                AudioChannels = 2,
                AudioSampleRate = 48000,
            },
            Probe(data));
        Assert.IsTrue(Probe(data[..60]).IsPartial);
    }

    [TestMethod]
    public void Probe_Unknown_IsPartial()
    {
        Assert.AreEqual(new MediaProbeInfo { IsPartial = true }, Probe(new byte[100]));
        Assert.AreEqual(new MediaProbeInfo { IsPartial = true }, Probe(Riff("XXXX")));
    }
}
