// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA5351 // The tests compare the managed MD5 and the identifier with the platform MD5 (RFC 1321); /ID is not a security control.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the managed MD5 and the deterministic file identifier (T27.01.05). The managed digest is checked against the published test
/// suite of RFC 1321 appendix A.5 and, for every length that matters to the padding rules, against the digest of the platform. The
/// identifier is checked against the platform MD5 of the bytes in front of the cross-reference section, which the tests find by looking for
/// the keyword in the finished file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FileIdentifierTests
{
    // Builds a complete file whose identifier comes from a FileIdentifier; the objects are the catalog, the page tree root and "extra"
    // dictionaries whose /Marker entry makes the content differ.
    private static byte[] BuildFile(string marker, bool forceManaged = false, Stream? destination = null, int bufferSize = CountingOutput.DefaultBufferSize, int extraObjects = 3)
    {
        MemoryStream memory = new();
        using FileIdentifier identifier = new(forceManaged);
        using CountingOutput output = new(identifier.CreateStream(destination ?? memory), bufferSize);
        PdfObjectWriter objects = new(output);
        PdfFileStructure.WriteHeader(output, 1, 7);
        WriteDictionary(objects, 1, "Catalog", marker);
        WriteDictionary(objects, 2, "Pages", marker);
        for (int index = 0; index < extraObjects; index++)
        {
            WriteDictionary(objects, objects.AllocateObjectNumber(), "Extra", marker);
        }

        byte[] id = new byte[16];
        identifier.GetIdentifier(output, id);
        PdfFileStructure.WriteTrailer(objects, id);
        output.Flush();
        return memory.ToArray();
    }

    private static void WriteDictionary(PdfObjectWriter objects, int number, string type, string marker)
    {
        PdfValueWriter values = objects.BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName(type);
        values.WriteName("Marker"u8);
        values.WriteLiteralString(Encoding.ASCII.GetBytes(marker));
        values.EndDictionary();
        objects.EndObject();
    }

    // The bytes in front of the cross-reference section: everything up to the keyword at the offset that startxref gives.
    private static (byte[] Prefix, string[] IdEntries) SplitFile(byte[] file)
    {
        string text = Encoding.Latin1.GetString(file);
        int startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
        int offsetStart = startxref + "startxref\n".Length;
        int tableOffset = int.Parse(text.AsSpan(offsetStart, text.IndexOf('\n', offsetStart) - offsetStart), System.Globalization.CultureInfo.InvariantCulture);
        int idStart = text.IndexOf("/ID[", StringComparison.Ordinal) + 4;
        string ids = text[idStart..text.IndexOf(']', idStart)];
        return (file[..tableOffset], ids.Split(['<', '>'], StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Md5Hex(ReadOnlySpan<byte> data)
    {
        Span<byte> digest = stackalloc byte[16];
        ManagedMd5.HashData(data, digest);
        return Convert.ToHexStringLower(digest);
    }

    // ManagedMd5 -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [DataRow("", "d41d8cd98f00b204e9800998ecf8427e")]
    [DataRow("a", "0cc175b9c0f1b6a831c399e269772661")]
    [DataRow("abc", "900150983cd24fb0d6963f7d28e17f72")]
    [DataRow("message digest", "f96b697d7cb7938d525a2f31aaf161d0")]
    [DataRow("abcdefghijklmnopqrstuvwxyz", "c3fcd3d76192e4007dfb496cca67e13b")]
    [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", "d174ab98d277d9f5a5611c2c9f419d9f")]
    [DataRow("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "57edf4a22be3c955ac49da2e2107b67a")]
    public void ManagedMd5_Rfc1321TestSuite_MatchesThePublishedDigests(string message, string expected)
    {
        Assert.AreEqual(expected, Md5Hex(Encoding.ASCII.GetBytes(message)));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void ManagedMd5_OneMillionLowercaseAs_MatchesTheKnownDigest()
    {
        ManagedMd5 md5 = new();
        byte[] chunk = new byte[1000];
        Array.Fill(chunk, (byte)'a');
        for (int index = 0; index < 1000; index++)
        {
            md5.Append(chunk);
        }

        Span<byte> digest = stackalloc byte[16];
        md5.GetCurrentHash(digest);

        Assert.AreEqual("7707d6ae4e027c70eea2a935c2296f21", Convert.ToHexStringLower(digest));
        Assert.AreEqual(1_000_000, md5.Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void ManagedMd5_EveryLengthAroundThePaddingBoundaries_MatchesThePlatformDigest()
    {
        // Lengths 0 to 200 cross the 55/56/63/64 byte limits of the padding and the second and third block.
        byte[] data = new byte[200];
        new Random(20261211).NextBytes(data);
        for (int length = 0; length <= data.Length; length++)
        {
            string expected = Convert.ToHexStringLower(MD5.HashData(data.AsSpan(0, length)));
            Assert.AreEqual(expected, Md5Hex(data.AsSpan(0, length)), "length " + length);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(1000)]
    public void ManagedMd5_AppendedInPiecesOfAnySize_GivesTheDigestOfTheWhole(int pieceSize)
    {
        byte[] data = new byte[2500];
        new Random(pieceSize).NextBytes(data);
        ManagedMd5 md5 = new();

        for (int offset = 0; offset < data.Length; offset += pieceSize)
        {
            md5.Append(data.AsSpan(offset, Math.Min(pieceSize, data.Length - offset)));
        }

        byte[] digest = new byte[16];
        md5.GetCurrentHash(digest);
        CollectionAssert.AreEqual(MD5.HashData(data), digest);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void ManagedMd5_GetCurrentHash_DoesNotEndTheMessage_AndResetStartsOver()
    {
        ManagedMd5 md5 = new();
        byte[] first = new byte[16];
        byte[] second = new byte[16];

        md5.Append("abc"u8);
        md5.GetCurrentHash(first);
        md5.GetCurrentHash(second);
        CollectionAssert.AreEqual(first, second, "Asking twice must give the same digest.");
        md5.Append("defghijklmnopqrstuvwxyz"u8);
        md5.GetCurrentHash(second);
        CollectionAssert.AreEqual(MD5.HashData("abcdefghijklmnopqrstuvwxyz"u8), second);

        md5.Reset();
        md5.GetCurrentHash(first);
        CollectionAssert.AreEqual(MD5.HashData(default(ReadOnlySpan<byte>)), first);
        Assert.AreEqual(0, md5.Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void ManagedMd5_WithAShortDestination_Throws()
    {
        ManagedMd5 md5 = new();

        _ = Assert.ThrowsExactly<ArgumentException>(() => md5.GetCurrentHash(new byte[15]));
    }

    // FileIdentifier ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_IsTheMd5OfEveryByteBeforeTheCrossReferenceSection_InBothEntries()
    {
        byte[] file = BuildFile("one");

        (byte[] prefix, string[] ids) = SplitFile(file);

        string expected = Convert.ToHexString(MD5.HashData(prefix));
        Assert.HasCount(2, ids);
        Assert.AreEqual(expected, ids[0]);
        Assert.AreEqual(expected, ids[1]);
        Assert.IsTrue(Encoding.Latin1.GetString(prefix).EndsWith("endobj\n", StringComparison.Ordinal), "The prefix ends with the last object.");
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_WithTheManagedDigest_IsTheSameAsWithThePlatformDigest()
    {
        CollectionAssert.AreEqual(BuildFile("managed"), BuildFile("managed", forceManaged: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_UsesThePlatformDigestWhereThereIsOne_AndTheManagedOneWhenForced()
    {
        using FileIdentifier platform = new();
        using FileIdentifier managed = new(forceManaged: true);

        Assert.IsFalse(platform.UsesManagedMd5, "The test platform has MD5.");
        Assert.IsTrue(managed.UsesManagedMd5);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [Requirement("FR-PDF-007")]
    public void Identifier_SameInput_GivesTheSameBytes_AndAnyChangeChangesTheIdentifier()
    {
        byte[] first = BuildFile("same");
        byte[] second = BuildFile("same");
        byte[] other = BuildFile("samf");

        CollectionAssert.AreEqual(first, second);
        Assert.AreNotEqual(SplitFile(first).IdEntries[0], SplitFile(other).IdEntries[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [Requirement("FR-PDF-038")]
    public void Identifier_OnANonSeekableStreamAndASmallBuffer_GivesTheBytesOfAMemoryStream()
    {
        byte[] expected = BuildFile("pipe", extraObjects: 200);
        MemoryStream sink = new();

        byte[] viaPipe = BuildFile("pipe", destination: new NonSeekableStream(sink), bufferSize: 53, extraObjects: 200);

        Assert.IsEmpty(viaPipe, "The memory stream of the helper stays empty when a destination is given.");
        CollectionAssert.AreEqual(expected, sink.ToArray());
        (byte[] prefix, string[] ids) = SplitFile(sink.ToArray());
        Assert.AreEqual(Convert.ToHexString(MD5.HashData(prefix)), ids[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public async Task Identifier_WhenTheOutputIsFlushedAsynchronously_HashesTheSameBytes()
    {
        MemoryStream memory = new();
        using FileIdentifier identifier = new();
        using CountingOutput output = new(identifier.CreateStream(memory));
        PdfObjectWriter objects = new(output);
        PdfFileStructure.WriteHeader(output, 2, 0);
        WriteDictionary(objects, 1, "Catalog", "async");
        WriteDictionary(objects, 2, "Pages", "async");

        await output.FlushAsync();
        byte[] id = new byte[16];
        identifier.GetIdentifier(id);

        CollectionAssert.AreEqual(MD5.HashData(memory.ToArray()), id);
        Assert.AreEqual(memory.Length, identifier.HashedLength);
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_WhenTheOutputDidNotWriteThroughItsStream_Throws()
    {
        using FileIdentifier identifier = new();
        using CountingOutput output = new(new MemoryStream());
        output.Write("%PDF-1.7\n"u8);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => identifier.GetIdentifier(output, new byte[16]));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_StreamWrapper_IsForwardOnlyAndWriteOnly()
    {
        using FileIdentifier identifier = new();
        using Stream stream = identifier.CreateStream(new MemoryStream());

        Assert.IsTrue(stream.CanWrite);
        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.Position);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.Length);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_WithBadArguments_Throws()
    {
        using FileIdentifier identifier = new();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => identifier.CreateStream(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => identifier.CreateStream(new MemoryStream(new byte[1], writable: false)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => identifier.GetIdentifier(null!, new byte[16]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => identifier.GetIdentifier(new byte[15]));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void Identifier_AfterDispose_ThrowsOnUse_AndDisposingTwiceIsAllowed()
    {
        FileIdentifier identifier = new();
        identifier.Dispose();
        identifier.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => identifier.Append("x"u8));
        _ = Assert.Throws<ObjectDisposedException>(() => identifier.GetIdentifier(new byte[16]));
    }
}
