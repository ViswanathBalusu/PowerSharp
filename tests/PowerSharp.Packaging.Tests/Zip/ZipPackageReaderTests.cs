// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipPackageReader"/>, the public face of the ZIP reader for readers of formats that are not OPC packages (T23.01.01,
/// FR-PKG-003, FR-PKG-009, FR-PKG-034): the entry list with readability verdicts, lookup by exact name, data offsets, the local extra field
/// length, entry streams and the safe XML reader of an entry. Archives are built byte by byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-009")]
public sealed class ZipPackageReaderTests
{
    private sealed class Fixture : IDisposable
    {
        public Fixture(ZipBuilder builder)
        {
            Source = new MemoryStream(builder.Build(), writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Reader = ZipPackageReader.Open(Source, Scope);
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipPackageReader Reader { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    [TestMethod]
    public void Open_ListsEntriesInDirectoryOrderWithTheirDeclaredValues()
    {
        var builder = new ZipBuilder();
        builder.Add("a.txt", Utf8("hello"));
        builder.Add("dir/b.bin", [1, 2, 3]);
        using var fixture = new Fixture(builder);

        Assert.AreEqual(2, fixture.Reader.Entries.Count);
        ZipPackageEntry first = fixture.Reader.Entries[0];
        Assert.AreEqual(0, first.Index);
        Assert.AreEqual("a.txt", first.Name);
        Assert.AreEqual(5, first.UncompressedSize);
        Assert.AreEqual(5, first.CompressedSize);
        Assert.AreEqual(0, first.Method);
        Assert.AreEqual(0x3610A686u, first.Crc32, "CRC-32 of the ASCII text 'hello'.");
        Assert.AreEqual(0, first.LocalHeaderOffset);
        Assert.AreEqual(35, first.DataOffset, "30 fixed bytes plus the 5 bytes of the name.");
        Assert.IsTrue(first.IsReadable);
        Assert.IsFalse(first.IsFolder);

        ZipPackageEntry second = fixture.Reader.Entries[1];
        Assert.AreEqual(1, second.Index);
        Assert.AreEqual(35 + 5, second.LocalHeaderOffset);
        Assert.AreEqual(second.LocalHeaderOffset + 30 + 9, second.DataOffset);
        Assert.AreEqual(0, fixture.Codes.Length);
    }

    [TestMethod]
    public void TryGetEntry_FindsReadableEntriesByExactName()
    {
        var builder = new ZipBuilder();
        builder.Add("Content.xml", Utf8("x"));
        using var fixture = new Fixture(builder);

        Assert.IsTrue(fixture.Reader.TryGetEntry("Content.xml", out ZipPackageEntry? entry));
        Assert.AreEqual("Content.xml", entry.Name);
        Assert.IsFalse(fixture.Reader.TryGetEntry("content.xml", out _), "Names compare ordinally.");
        Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Reader.TryGetEntry(null!, out _));
    }

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Open_DuplicateNameUpToAsciiCase_LeavesTheLaterEntryUnreadableWithPs0612()
    {
        var builder = new ZipBuilder();
        builder.Add("A.txt", Utf8("first"));
        builder.Add("a.txt", Utf8("second"));
        using var fixture = new Fixture(builder);

        Assert.IsTrue(fixture.Reader.Entries[0].IsReadable);
        Assert.IsFalse(fixture.Reader.Entries[1].IsReadable);
        Assert.AreEqual(-1, fixture.Reader.Entries[1].DataOffset);
        Assert.IsFalse(fixture.Reader.TryGetEntry("a.txt", out _));
        Assert.IsTrue(fixture.Reader.TryGetEntry("A.txt", out _));
        CollectionAssert.AreEqual(s_duplicateCodes, fixture.Codes);
    }

    private static readonly string[] s_duplicateCodes = ["PS0612"];

    [TestMethod]
    public void Open_FolderEntry_IsAFolderThatIsNotReadable()
    {
        var builder = new ZipBuilder();
        builder.Add("META-INF/", []);
        builder.Add("META-INF/manifest.xml", Utf8("<a/>"));
        using var fixture = new Fixture(builder);

        Assert.IsTrue(fixture.Reader.Entries[0].IsFolder);
        Assert.IsFalse(fixture.Reader.Entries[0].IsReadable);
        Assert.IsFalse(fixture.Reader.TryGetEntry("META-INF/", out _));
        Assert.IsTrue(fixture.Reader.TryGetEntry("META-INF/manifest.xml", out _));
        Assert.AreEqual(0, fixture.Codes.Length, "A folder item is not reported.");
    }

    [TestMethod]
    public void OpenEntry_ReturnsTheDecompressedBytes_AndRefusesUnreadableEntries()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("deflated.txt", Utf8(new string('x', 2000))) { Method = ZipEntrySpec.MethodDeflate });
        builder.Add("dir/", []);
        using var fixture = new Fixture(builder);

        Assert.IsTrue(fixture.Reader.TryGetEntry("deflated.txt", out ZipPackageEntry? entry));
        Assert.IsTrue(entry.CompressedSize < 2000);
        using (Stream stream = fixture.Reader.OpenEntry(entry))
        {
            Assert.AreEqual(new string('x', 2000), new StreamReader(stream, Encoding.UTF8).ReadToEnd());
        }

        Assert.ThrowsExactly<ArgumentException>(() => fixture.Reader.OpenEntry(fixture.Reader.Entries[1]));
        Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Reader.OpenEntry(null!));
    }

    [TestMethod]
    public void GetLocalExtraFieldLength_ReadsTheLocalHeader()
    {
        var builder = new ZipBuilder();
        builder.Add("plain.txt", Utf8("a"));
        var withExtra = new ZipEntrySpec("extra.txt", Utf8("b"));
        withExtra.LocalExtraFields.Add(new ZipExtraField(0xCAFE, [1, 2, 3, 4]));
        builder.Add(withExtra);
        using var fixture = new Fixture(builder);

        Assert.AreEqual(0, fixture.Reader.GetLocalExtraFieldLength(fixture.Reader.Entries[0]));
        Assert.AreEqual(8, fixture.Reader.GetLocalExtraFieldLength(fixture.Reader.Entries[1]), "A 4-byte header plus 4 bytes of data.");
    }

    [TestMethod]
    [DataRow(0x7FFFFFF0UL, DisplayName = "just below 2 GiB, a position that a MemoryStream still accepts")]
    [DataRow(0x80000000UL, DisplayName = "2 GiB, from where a MemoryStream refuses a position")]
    [DataRow(0xFFFFFFF0UL, DisplayName = "just below the 32-bit marker value")]
    [DataRow(1UL << 40, DisplayName = "1 TiB")]
    [DataRow((ulong)long.MaxValue, DisplayName = "the largest offset that an entry can hold")]
    public void GetLocalExtraFieldLength_ForAnEntryWhoseHeaderOffsetLiesBeyondTheSource_IsZero(ulong offset)
    {
        // The entry is unreadable (its header is not in the source), but it is in the list, and the method is documented to return 0 for a header that
        // cannot be read: the offset never reaches the seek of the source as it is.
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("far.xml", Utf8("<a/>")) { CentralLocalHeaderOffset = offset });
        builder.Add("ok.xml", Utf8("<a/>"));
        using var fixture = new Fixture(builder);

        ZipPackageEntry far = fixture.Reader.Entries[0];
        Assert.IsFalse(far.IsReadable);
        Assert.AreEqual((long)offset, far.LocalHeaderOffset);

        Assert.AreEqual(0, fixture.Reader.GetLocalExtraFieldLength(far));
        Assert.AreEqual(0, fixture.Reader.GetLocalExtraFieldLength(fixture.Reader.Entries[1]), "A readable entry is still answered.");
    }

    [TestMethod]
    [Requirement("FR-PKG-440")]
    public void CreateXmlReader_AppliesTheDtdPolicyOfTheOptions()
    {
        const string Xml = "<!DOCTYPE r [<!ENTITY e \"v\">]><r xmlns=\"urn:t\"/>";
        var builder = new ZipBuilder();
        builder.Add("part.xml", Utf8(Xml));
        using var fixture = new Fixture(builder);
        ZipPackageEntry entry = fixture.Reader.Entries[0];

        using (XmlReader ignoring = fixture.Reader.CreateXmlReader(entry, new SafeXmlReaderOptions(XmlDtdPolicy.Ignore)))
        {
            Assert.AreEqual(XmlNodeType.Element, ignoring.MoveToContent());
            Assert.AreEqual("r", ignoring.LocalName);
            Assert.AreEqual("urn:t", ignoring.NamespaceURI);
        }

        using XmlReader prohibiting = fixture.Reader.CreateXmlReader(entry, SafeXmlReaderOptions.Default);
        Assert.ThrowsExactly<XmlException>(() => prohibiting.MoveToContent());
    }

    [TestMethod]
    [Requirement("FR-PKG-444")]
    public void CreateXmlReader_ReplacesForbiddenCharactersBecauseTheEntryCanBeOpenedAgain()
    {
        var builder = new ZipBuilder();
        builder.Add("part.xml", Utf8("<r>a\u0001b</r>"));
        using var fixture = new Fixture(builder);

        using XmlReader reader = fixture.Reader.CreateXmlReader(fixture.Reader.Entries[0], SafeXmlReaderOptions.Default);

        reader.MoveToContent();
        Assert.AreEqual("a�b", reader.ReadElementContentAsString());
        CollectionAssert.AreEqual(s_recoveryCodes, fixture.Codes);
    }

    private static readonly string[] s_recoveryCodes = ["PS0692"];

    [TestMethod]
    public void Open_NotAZipArchive_ThrowsCorruptDocument()
    {
        using var source = new MemoryStream(Utf8("This is just a text that is longer than the end of central directory record."));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.ThrowsExactly<CorruptDocumentException>(() => ZipPackageReader.Open(source, scope));
    }

    [TestMethod]
    public void Open_ArgumentChecks()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var source = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => ZipPackageReader.Open(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipPackageReader.Open(source, null!));
    }
}
