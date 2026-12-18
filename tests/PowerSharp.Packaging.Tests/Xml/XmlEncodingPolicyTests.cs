// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Xml;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>Tests of the prefix inspection of <see cref="XmlEncodingPolicy"/> (T06.06.06, XML 1.0 Appendix F, FR-PKG-442, FR-PKG-443).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-442")]
[Requirement("FR-PKG-443")]
public sealed class XmlEncodingPolicyTests
{
    private static XmlEncodingPolicy.XmlPrefix Inspect(byte[] bytes)
    {
        return XmlEncodingPolicy.Inspect(bytes);
    }

    [TestMethod]
    public void Inspect_PlainUtf8Declaration_ReadsVersionAndEncoding()
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><a/>"));

        Assert.AreEqual(XmlByteFamily.AsciiCompatible, prefix.Family);
        Assert.AreEqual(0, prefix.BomLength);
        Assert.AreEqual("1.0", prefix.Version);
        Assert.AreEqual("UTF-8", prefix.DeclaredEncoding);
        Assert.IsFalse(prefix.IsXml11);
    }

    [TestMethod]
    public void Inspect_NoDeclaration_HasNoVersion()
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect(Encoding.UTF8.GetBytes("<a/>"));

        Assert.AreEqual(XmlByteFamily.AsciiCompatible, prefix.Family);
        Assert.IsNull(prefix.Version);
        Assert.IsNull(prefix.DeclaredEncoding);
    }

    [TestMethod]
    public void Inspect_EmptyInput_IsAsciiCompatibleWithoutDeclaration()
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect([]);

        Assert.AreEqual(XmlByteFamily.AsciiCompatible, prefix.Family);
        Assert.IsNull(prefix.Version);
    }

    [TestMethod]
    [DataRow("<?xml version='1.0' encoding='windows-1252'?>", "windows-1252")]
    [DataRow("<?xml\tversion = \"1.0\"\r\n encoding\n=\n'ISO-8859-1'  ?>", "ISO-8859-1")]
    [DataRow("<?xml version=\"1.0\"?>", null)]
    public void Inspect_DeclarationForms_ReadTheEncoding(string declaration, string? expected)
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect(Encoding.ASCII.GetBytes(declaration + "<a/>"));

        Assert.AreEqual("1.0", prefix.Version);
        Assert.AreEqual(expected, prefix.DeclaredEncoding);
    }

    [TestMethod]
    [DataRow("<?xml version=\"1.0\" encoding=\"UTF-8\"")]
    [DataRow("<?xml encoding=\"UTF-8\"?>")]
    [DataRow("<?xmlversion=\"1.0\"?>")]
    [DataRow("<?xml version=\"1.0\"encoding=\"UTF-8\"?>")]
    [DataRow("<?xml version=1.0?>")]
    public void Inspect_IncompleteOrMalformedDeclaration_IsTreatedAsAbsent(string text)
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect(Encoding.ASCII.GetBytes(text));

        Assert.IsNull(prefix.Version);
        Assert.IsNull(prefix.DeclaredEncoding);
    }

    [TestMethod]
    public void Inspect_Utf8Bom_IsRecognized()
    {
        XmlEncodingPolicy.XmlPrefix prefix = Inspect([0xEF, 0xBB, 0xBF, .. Encoding.ASCII.GetBytes("<?xml version=\"1.0\"?>")]);

        Assert.AreEqual(XmlByteFamily.Utf8Bom, prefix.Family);
        Assert.AreEqual(3, prefix.BomLength);
        Assert.AreEqual("1.0", prefix.Version);
    }

    [TestMethod]
    [DataRow(false, true, (int)XmlByteFamily.Utf16LittleEndian, 2)]
    [DataRow(true, true, (int)XmlByteFamily.Utf16BigEndian, 2)]
    [DataRow(false, false, (int)XmlByteFamily.Utf16LittleEndian, 0)]
    [DataRow(true, false, (int)XmlByteFamily.Utf16BigEndian, 0)]
    public void Inspect_Utf16_IsRecognizedWithAndWithoutBom(bool bigEndian, bool bom, int family, int bomLength)
    {
        var encoding = new UnicodeEncoding(bigEndian, bom);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("<?xml version=\"1.1\" encoding=\"UTF-16\"?><a/>")];

        XmlEncodingPolicy.XmlPrefix prefix = Inspect(bytes);

        Assert.AreEqual((XmlByteFamily)family, prefix.Family);
        Assert.AreEqual(bomLength, prefix.BomLength);
        Assert.AreEqual("1.1", prefix.Version);
        Assert.AreEqual("UTF-16", prefix.DeclaredEncoding);
        Assert.IsTrue(prefix.IsXml11);

        // The offset names the byte of the last version digit.
        Assert.AreEqual((byte)'1', bytes[prefix.VersionMinorByteOffset]);
        bytes[prefix.VersionMinorByteOffset] = (byte)'0';
        Assert.AreEqual("1.0", Inspect(bytes).Version);
    }

    [TestMethod]
    public void Inspect_Utf32_IsLeftToTheFrameworkReader()
    {
        byte[] bytes = new UTF32Encoding(bigEndian: false, byteOrderMark: true).GetPreamble()
            .Concat(new UTF32Encoding(bigEndian: false, byteOrderMark: true).GetBytes("<?xml version=\"1.0\"?>")).ToArray();

        XmlEncodingPolicy.XmlPrefix prefix = Inspect(bytes);

        Assert.AreEqual(XmlByteFamily.Other, prefix.Family);
        Assert.IsNull(prefix.Version);
    }

    [TestMethod]
    public void Inspect_DeclarationBeyondThePrefixLength_IsTreatedAsAbsent()
    {
        string text = "<?xml" + new string(' ', XmlEncodingPolicy.PrefixLength) + "version=\"1.0\"?>";

        XmlEncodingPolicy.XmlPrefix prefix = Inspect(Encoding.ASCII.GetBytes(text));

        Assert.IsNull(prefix.Version);
    }

    [TestMethod]
    [DataRow("windows-1252", 1252)]
    [DataRow("ISO-8859-1", 28591)]
    [DataRow("Shift_JIS", 932)]
    [DataRow("utf-8", 65001)]
    [DataRow("UTF-16", 1200)]
    public void Resolve_KnownNames_GiveTheEncodingWithoutRegisteringAProvider(string name, int codePage)
    {
        Assert.AreEqual(codePage, XmlEncodingPolicy.Resolve(name)?.CodePage);
    }

    [TestMethod]
    public void Resolve_UnknownName_GivesNull()
    {
        Assert.IsNull(XmlEncodingPolicy.Resolve("x-no-such-encoding"));
    }

    // ---- Prepare: the length of a short part and the pooled prefix buffer (T21.13.04) ----------------------------------------------------

    private static XmlEncodingPolicy.PreparedInput Prepare(Stream input, long lengthHint, bool pooled)
    {
        return XmlEncodingPolicy.Prepare(input, SafeXmlReaderOptions.Default, null, null, lengthHint, pooled);
    }

    [TestMethod]
    [DataRow(1L)]
    [DataRow(25L)]
    [DataRow(4095L)]
    public void Prepare_ShortPartOfKnownLength_SaysItsLengthToTheFrameworkReader(long length)
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes("<a>text</a>"));

        Stream stream = Prepare(input, length, pooled: false).Stream!;

        Assert.IsTrue(stream.CanSeek);
        Assert.AreEqual(length, stream.Length);
        Assert.AreEqual(0L, stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 1);
    }

    [TestMethod]
    [DataRow(-1L)]
    [DataRow(0L)]
    [DataRow(4096L)]
    [DataRow(1_000_000L)]
    public void Prepare_UnknownOrLongPart_KeepsTheDefaultBuffersOfTheFrameworkReader(long length)
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes("<a>text</a>"));

        Stream stream = Prepare(input, length, pooled: false).Stream!;

        Assert.IsFalse(stream.CanSeek);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Length);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Prepare_ReplaysThePrefixAndTheRestOfTheInput_PooledOrNot(bool pooled)
    {
        string text = "<?xml version=\"1.0\"?><a>" + new string('x', 3000) + "</a>";
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        using var input = new MemoryStream(bytes);

        XmlEncodingPolicy.PreparedInput prepared = Prepare(input, bytes.Length, pooled);
        using var copy = new MemoryStream();
        prepared.Stream!.CopyTo(copy);

        CollectionAssert.AreEqual(bytes, copy.ToArray());
        Assert.AreEqual((long)bytes.Length, prepared.Stream!.Position);
        Assert.AreEqual(pooled, prepared.Replay is not null);
        prepared.Replay?.Dispose();
    }

    [TestMethod]
    public void Prepare_Pooled_GivesTheBufferBackWhenTheReplayIsDisposed_AndLeavesTheInputOpen()
    {
        byte[] bytes = Encoding.ASCII.GetBytes("<a>text</a>");
        using var input = new MemoryStream(bytes);
        XmlEncodingPolicy.PreparedInput prepared = Prepare(input, bytes.Length, pooled: true);

        prepared.Replay!.Dispose();
        prepared.Replay.Dispose();

        Assert.IsTrue(input.CanRead);
        Assert.ThrowsExactly<ObjectDisposedException>(() => prepared.Stream!.ReadByte());
    }

    [TestMethod]
    public void Prepare_Pooled_ReadsAtMostThePrefixLengthAheadWhateverTheSizeOfTheBuffer()
    {
        // A buffer from the pool may be longer than the prefix; the policy must not read more than PrefixLength bytes ahead, whatever the buffer holds.
        byte[] bytes = Encoding.ASCII.GetBytes("<a>" + new string('y', 5000) + "</a>");
        using var input = new MemoryStream(bytes);

        XmlEncodingPolicy.PreparedInput prepared = Prepare(input, -1, pooled: true);

        Assert.AreEqual(XmlEncodingPolicy.PrefixLength, input.Position);
        prepared.Replay!.Dispose();
    }
}
