// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-163")]
public sealed class DigitalSourceTypeWriterTests
{
    private const string Generated = DigitalSourceTypeWriter.TrainedAlgorithmicMedia;
    private const string Edited = DigitalSourceTypeWriter.CompositeWithTrainedAlgorithmicMedia;

    private const string OtherXmp =
        """<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" dc:format="image/png"/></rdf:RDF></x:xmpmeta>""";

    [TestMethod]
    public void Png_GetsOneChunk_AndKeepsEveryOther()
    {
        byte[] file = ProvenanceDecks.Png(("tEXt", "Title\0A"u8.ToArray()));

        Assert.AreEqual(DigitalSourceTypeOutcome.Written, DigitalSourceTypeWriter.TryWrite(file, Generated, out byte[]? marked));

        Assert.AreEqual(Generated, DigitalSourceTypeWriter.Read(marked!));
        List<(string Type, byte[] Whole)> before = Chunks(file), after = Chunks(marked!);
        Assert.AreEqual("iTXt", after[1].Type);
        AssertCrc(after[1].Whole);
        after.RemoveAt(1);
        Assert.IsTrue(before.Select(static chunk => Convert.ToHexString(chunk.Whole)).SequenceEqual(after.Select(static chunk => Convert.ToHexString(chunk.Whole))));
    }

    [TestMethod]
    public void Jpeg_GetsOneSegment_BehindJfif()
    {
        byte[] file = ProvenanceDecks.Jpeg();

        Assert.AreEqual(DigitalSourceTypeOutcome.Written, DigitalSourceTypeWriter.TryWrite(file, Generated, out byte[]? marked));

        Assert.AreEqual(Generated, DigitalSourceTypeWriter.Read(marked!));
        int added = marked!.Length - file.Length;
        const int Place = 20;
        Assert.AreEqual(0xE1, marked[Place + 1]);
        Assert.AreEqual(added - 2, BinaryPrimitives.ReadUInt16BigEndian(marked.AsSpan(Place + 2)));
        CollectionAssert.AreEqual(file, (byte[])[.. marked[..Place], .. marked[(Place + added)..]], "All other bytes stay.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherMetadata_Stays_AndTheSecondMarkReplacesTheFirst(bool compressed)
    {
        byte[] text = Encoding.UTF8.GetBytes(OtherXmp);
        byte[] file = ProvenanceDecks.Png(("iTXt", [.. "XML:com.adobe.xmp\0"u8, compressed ? (byte)1 : (byte)0, 0, 0, 0, .. compressed ? Deflate(text) : text]));

        Assert.IsNull(DigitalSourceTypeWriter.Read(file));
        Assert.AreEqual(DigitalSourceTypeOutcome.Written, DigitalSourceTypeWriter.TryWrite(file, Generated, out byte[]? first));
        Assert.AreEqual(DigitalSourceTypeOutcome.Unchanged, DigitalSourceTypeWriter.TryWrite(first!, Generated, out _));
        Assert.AreEqual(DigitalSourceTypeOutcome.Written, DigitalSourceTypeWriter.TryWrite(first!, Edited, out byte[]? second));

        Assert.AreEqual(Edited, DigitalSourceTypeWriter.Read(second!));
        string content = Encoding.UTF8.GetString(second!);
        Assert.Contains("dc:format=\"image/png\"", content);
        Assert.DoesNotContain(Generated + "<", content);
        Assert.AreEqual(1, Chunks(second!).Count(static chunk => chunk.Type == "iTXt"));
    }

    [TestMethod]
    public void DamagedMetadata_IsReplaced()
    {
        byte[] file = ProvenanceDecks.Jpeg((0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. "<x:xmpmeta"u8]));

        Assert.AreEqual(DigitalSourceTypeOutcome.Written, DigitalSourceTypeWriter.TryWrite(file, Edited, out byte[]? marked));

        Assert.AreEqual(Edited, DigitalSourceTypeWriter.Read(marked!));
    }

    [TestMethod]
    public void ADocumentType_IsNotRead()
    {
        byte[] file = ProvenanceDecks.Jpeg((0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.UTF8.GetBytes("<!DOCTYPE a [<!ENTITY e \"x\">]>" + OtherXmp)]));

        Assert.IsNull(DigitalSourceTypeWriter.Read(file));
    }

    [TestMethod]
    public void AFileWithAManifest_StaysAsItIs()
    {
        Assert.AreEqual(DigitalSourceTypeOutcome.Signed, DigitalSourceTypeWriter.TryWrite(ProvenanceDecks.Png(("caBX", [0, 0, 0, 8])), Generated, out byte[]? png));
        Assert.AreEqual(DigitalSourceTypeOutcome.Signed, DigitalSourceTypeWriter.TryWrite(ProvenanceDecks.Jpeg((0xEB, [.. "JP"u8, 0, 1, 0, 0, 0, 1])), Generated, out byte[]? jpeg));
        Assert.IsNull(png);
        Assert.IsNull(jpeg);
    }

    [TestMethod]
    public void APacketWithoutRoom_IsNotWritten()
    {
        // The packet fills its segment to the last byte, so that nothing more fits.
        int room = ushort.MaxValue - 2 - "http://ns.adobe.com/xap/1.0/\0"u8.Length - Encoding.UTF8.GetByteCount(OtherXmp);
        string large = OtherXmp.Replace("image/png", "image/png" + new string('a', room), StringComparison.Ordinal);
        byte[] file = ProvenanceDecks.Jpeg((0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.UTF8.GetBytes(large)]));

        Assert.AreEqual(DigitalSourceTypeOutcome.TooLarge, DigitalSourceTypeWriter.TryWrite(file, Generated, out _));
    }

    [TestMethod]
    public void EveryCutOfAFile_GivesAnAnswerAndNoException()
    {
        foreach (byte[] file in new[] { ProvenanceDecks.Png(("iTXt", "XML:com.adobe.xmp\0"u8.ToArray())), ProvenanceDecks.Jpeg((0xE1, "http://ns.adobe.com/xap/1.0/\0<a"u8.ToArray())) })
        {
            for (int length = 0; length <= file.Length; length++)
            {
                _ = DigitalSourceTypeWriter.TryWrite(file.AsSpan(0, length), Generated, out _);
                _ = DigitalSourceTypeWriter.Read(file.AsSpan(0, length));
            }
        }

        Assert.AreEqual(DigitalSourceTypeOutcome.Unsupported, DigitalSourceTypeWriter.TryWrite("GIF89a"u8, Generated, out _));
        Assert.AreEqual(DigitalSourceTypeOutcome.Unsupported, DigitalSourceTypeWriter.TryWrite(ProvenanceDecks.Png().AsSpan(0, 40), Generated, out _));
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static void AssertCrc(byte[] chunk)
    {
        Assert.AreEqual(ProvenanceDecks.Crc(chunk.AsSpan(4, chunk.Length - 8)), BinaryPrimitives.ReadUInt32BigEndian(chunk.AsSpan(chunk.Length - 4)));
    }

    private static List<(string Type, byte[] Whole)> Chunks(byte[] file)
    {
        var chunks = new List<(string, byte[])>();
        for (int at = 8; at < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at)) + 12;
            chunks.Add((Encoding.ASCII.GetString(file, at + 4, 4), file[at..(at + length)]));
            at += length;
        }

        return chunks;
    }
}
