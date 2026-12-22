// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Media;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-003")]
[Requirement("FR-MED-004")]
public sealed class MediaSnifferTests
{
    private static readonly byte[] s_asf = Convert.FromHexString("3026B2758E66CF11A6D900AA0062CE6C");
    private static readonly byte[] s_streamProperties = new Guid("B7DC0791-A9B7-11CF-8EE6-00C00C205365").ToByteArray();
    private static readonly Guid s_audioStream = new("F8699E40-5B4D-11CF-A8FD-00805F5C442B");
    private static readonly Guid s_videoStream = new("BC19EFC0-5B4D-11CF-A8FD-00805F5C442B");

    private static byte[] Latin(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static byte[] Asf(params Guid[] streams)
    {
        var bytes = new List<byte>(s_asf);
        bytes.AddRange(new byte[14]);
        foreach (Guid stream in streams)
        {
            bytes.AddRange(s_streamProperties);
            byte[] size = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(size, 24 + 16 + 8);
            bytes.AddRange(size);
            bytes.AddRange(stream.ToByteArray());
            bytes.AddRange(new byte[8]);
        }

        return [.. bytes];
    }

    private static byte[] Ogg(params string[] codecs)
    {
        var bytes = new List<byte>();
        foreach (string codec in codecs)
        {
            bytes.AddRange(Latin("OggS\0\u0002"));
            bytes.AddRange(new byte[20]);
            bytes.Add(1);
            bytes.Add((byte)codec.Length);
            bytes.AddRange(Latin(codec));
        }

        return [.. bytes];
    }

    public static IEnumerable<object[]> Containers()
    {
        yield return [Latin("\0\0\0\u0018ftypisom\0\0\u0002\0isommp42"), MediaKind.Video, "video/mp4", "mp4"];
        yield return [Latin("\0\0\0\u0018ftypmp42\0\0\0\0isommp42"), MediaKind.Video, "video/mp4", "mp4"];
        yield return [Latin("\0\0\0\u0014ftypqt  \0\0\0\0qt  "), MediaKind.Video, "video/quicktime", "mov"];
        yield return [Latin("\0\0\0\u0018ftypM4A \0\0\0\0M4A mp42"), MediaKind.Audio, "audio/mp4", "m4a"];
        yield return [Latin("RIFF\u0024\0\0\0WAVEfmt "), MediaKind.Audio, "audio/wav", "wav"];
        yield return [Latin("RIFF\u0024\0\0\0AVI LIST"), MediaKind.Video, "video/avi", "avi"];
        yield return [Asf(s_audioStream), MediaKind.Audio, "audio/x-ms-wma", "wma"];
        yield return [Asf(s_audioStream, s_videoStream), MediaKind.Video, "video/x-ms-wmv", "wmv"];
        yield return [Asf(), MediaKind.Video, "video/x-ms-wmv", "wmv"];
        yield return [Latin("ID3\u0004\0\0\0\0\0\0"), MediaKind.Audio, "audio/mpeg", "mp3"];
        yield return [Latin("\u00FF\u00FB\u0090\u0064"), MediaKind.Audio, "audio/mpeg", "mp3"];
        yield return [Latin("\0\0\u0001\u00BA\u0044"), MediaKind.Video, "video/mpeg", "mpeg"];
        yield return [Ogg("\u0001vorbis"), MediaKind.Audio, "audio/ogg", "ogg"];
        yield return [Ogg("OpusHead"), MediaKind.Audio, "audio/ogg", "ogg"];
        yield return [Ogg("\u0001vorbis", "\u0080theora"), MediaKind.Video, "video/ogg", "ogv"];
        yield return [Latin("fLaC\0\0\0\u0022"), MediaKind.Audio, "audio/flac", "flac"];
        yield return [Latin("FORM\0\0\0\u0020AIFFCOMM"), MediaKind.Audio, "audio/aiff", "aiff"];
        yield return [Latin("FORM\0\0\0\u0020AIFCFVER"), MediaKind.Audio, "audio/aiff", "aiff"];
        yield return [Latin("MThd\0\0\0\u0006"), MediaKind.Audio, "audio/midi", "mid"];
    }

    [TestMethod]
    [DynamicData(nameof(Containers))]
    public void Container_IsRecognized_AndSetsTheAsset(byte[] data, MediaKind kind, string contentType, string extension)
    {
        Assert.AreEqual(new MediaSignature(kind, contentType, extension), MediaSniffer.Detect(data));

        var presentation = Presentation.Create();
        MediaAsset asset = presentation.Media.Add(new MemoryStream(data));
        Assert.AreEqual(kind, asset.Kind);
        Assert.AreEqual(contentType, asset.ContentType);
        Assert.AreEqual(extension, asset.FileExtension);
        Assert.AreSame(asset, presentation.Media.Add(data));
    }

    [TestMethod]
    [DynamicData(nameof(Containers))]
    public void EveryPrefix_IsReadWithoutPassingItsEnd(byte[] data, MediaKind kind, string contentType, string extension)
    {
        Assert.IsNotNull(contentType + extension + kind);
        for (int length = 0; length < data.Length; length++)
        {
            // An array of exactly the length throws when a byte behind it is read.
            _ = MediaSniffer.Detect(data.AsSpan(0, length).ToArray());
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("plain text")]
    [DataRow("\u00FF\u00FEA\0B\0")]
    [DataRow("\u00FF\u00D8\u00FF\u00E0")]
    [DataRow("RIFF\0\0\0\0WEBPVP8 ")]
    [DataRow("FORM\0\0\0\0ILBMBMHD")]
    [DataRow("\0\0\0\u0018ftypheic\0\0\0\0mif1")]
    [DataRow("PK\u0003\u0004")]
    public void OtherData_NeedsAContentType(string text)
    {
        byte[] data = Latin(text);
        var presentation = Presentation.Create();

        Assert.IsNull(MediaSniffer.Detect(data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Media.Add(data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Media.Add(new MemoryStream(data), fileExtension: "mp4"));
        MediaAsset asset = presentation.Media.Add(data, "video/x-other");
        Assert.AreEqual("video/x-other", asset.ContentType);
        Assert.IsNull(asset.FileExtension);
    }

    [TestMethod]
    [DataRow("audio/mp4", null, "audio/mp4", "m4a")]
    [DataRow(null, ".m4v", "video/mp4", "m4v")]
    [DataRow(null, "m4a", "audio/mp4", "m4a")]
    [DataRow("video/x-m4v", "m4v", "video/x-m4v", "m4v")]
    [DataRow("audio/wav", "wav", "video/mp4", "mp4")]
    [DataRow(null, "exe", "video/mp4", "mp4")]
    public void ValuesOfTheCaller_CountOnlyForTheSameContainer(string? contentType, string? extension, string expectedType, string expectedExtension)
    {
        var presentation = Presentation.Create();

        MediaAsset asset = presentation.Media.Add(Latin("\0\0\0\u0018ftypisom\0\0\u0002\0isommp42"), contentType, extension);

        Assert.AreEqual(expectedType, asset.ContentType);
        Assert.AreEqual(expectedExtension, asset.FileExtension);
    }
}
