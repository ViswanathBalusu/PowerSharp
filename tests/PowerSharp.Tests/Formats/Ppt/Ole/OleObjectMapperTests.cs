// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Drawing;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Ole;

/// <summary>
/// The OLE objects of a .ppt file (T22.15.03; FR-PPT-234 to FR-PPT-236, FR-PPT-238, FR-PPT-240), read from records written byte by byte after [MS-PPT] and
/// links written after [MS-OLEDS]. No object is opened or run.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OleObjectMapperTests
{
    private static readonly Guid s_class = new("00020820-0000-0000-C000-000000000046");
    private static readonly Guid s_file = new("00000303-0000-0000-C000-000000000046");
    private static readonly Guid s_item = new("00000304-0000-0000-C000-000000000046");
    private static readonly Guid s_composite = new("00000309-0000-0000-C000-000000000046");
    private static readonly Guid s_url = new("79EAC9E0-BAF9-11CE-8C82-00AA004BA90B");

    private static readonly byte[] s_storage = ObjectRecords.Cfb(s_class, ("Contents", [.. Enumerable.Range(0, 5000).Select(static i => (byte)(i % 7))]));

    private static D Deck(byte[]? storage, Func<uint, byte[]> externalObject)
    {
        var deck = new D();
        ObjectRecords.AddPictures(deck);
        uint persistId = storage is null ? 0 : deck.AddObject(storage);
        deck.DocumentRecords.Add(ObjectRecords.List(externalObject(persistId)));
        ObjectRecords.AddSlide(deck, ObjectRecords.PictureFrame, DrawingFixture.OleFlag, 256, ObjectRecords.Reference(1));
        return deck;
    }

    private static OleObjectFrame Frame(Presentation presentation)
    {
        return (OleObjectFrame)presentation.Slides[0].Shapes.Shapes.Single();
    }

    private static OleObjectFrame Load(byte[]? storage, Func<uint, byte[]> externalObject)
    {
        return Frame(Deck(storage, externalObject).Load());
    }

    private static byte[] Data(OleObjectFrame frame)
    {
        return ObjectRecords.ReadAll(frame.FindAncestor<Slide>()!.Presentation!.Blobs.Get(((EmbeddedOle)frame.Source).Data.Data).OpenRead());
    }

    // ---- the view of the agent ----

    [TestMethod]
    [Requirement("FR-PPT-238")]
    [DataRow(0x03u, "excelWorksheet")]
    [DataRow(0x04u, "graph")]
    [DataRow(0x13u, "openDocumentSpreadsheet")]
    [DataRow(0x00u, null)]
    [DataRow(0x77u, null)]
    public void DeckView_HasTheKindThatTheFileStates(uint subType, string? expected)
    {
        using Presentation presentation = Deck(ObjectRecords.Stored(s_storage), id => ObjectRecords.Embed(1, id, "Some.Thing.1", subType: subType)).Load();

        string view = presentation.Describe(new DescribeOptions(DetailLevel.Content)).Deck.ToString()!;

        if (expected is null)
        {
            Assert.Contains("\"ole\":{\"progId\":\"Some.Thing.1\",\"displayAsIcon\"", view);
        }
        else
        {
            Assert.Contains("\"ole\":{\"progId\":\"Some.Thing.1\",\"kind\":\"" + expected + "\",\"displayAsIcon\"", view);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-238")]
    public void Kind_IsGoneWithTheDataItWasAbout()
    {
        using Presentation presentation = Deck(ObjectRecords.Stored(s_storage), static id => ObjectRecords.Embed(1, id, "Excel.Sheet.8", subType: 3)).Load();
        OleObjectFrame frame = Frame(presentation);
        Assert.AreEqual(PptOleObjectKind.ExcelWorksheet, OleObjectMapper.GetKind(frame));

        frame.SetSource(new LinkedOle(new Uri("other.docx", UriKind.Relative), false));

        Assert.IsNull(OleObjectMapper.GetKind(frame));
    }

    // ---- embedded objects ----

    [TestMethod]
    [Requirement("FR-PPT-234")]
    [Requirement("FR-PPT-235")]
    [DataRow(false)]
    [DataRow(true)]
    public void Embedded_HasTheStorageTheNamesAndThePreview(bool isCompressed)
    {
        OleObjectFrame frame = Load(
            isCompressed ? ObjectRecords.Compressed(s_storage) : ObjectRecords.Stored(s_storage), static id => ObjectRecords.Embed(1, id, "Excel.Sheet.8"));

        CollectionAssert.AreEqual(s_storage, Data(frame));
        Assert.AreEqual(OleDataKind.CompoundFile, ((EmbeddedOle)frame.Source).Data.Kind);
        Assert.AreEqual(s_class, ((EmbeddedOle)frame.Source).Data.ClassId);
        Assert.AreEqual("Excel.Sheet.8", frame.ProgId);
        Assert.AreEqual("Menu name", frame.ObjectName);
        Assert.AreEqual("Thing", frame.Name);
        Assert.IsFalse(frame.DisplayAsIcon);
        Assert.IsNotNull(frame.Preview);
        Assert.IsTrue(
            frame.Preserved.Any(static p => p.IsBinary && Encoding.Unicode.GetString(p.Data.Span[8..]) == "Clipboard name"), "The clipboard name is kept.");
    }

    [TestMethod]
    [Requirement("FR-PPT-234")]
    [DataRow(1u, false)]
    [DataRow(4u, true)]
    public void DrawAspect_TellsWhetherTheObjectIsAnIcon(uint aspect, bool isIcon)
    {
        Assert.AreEqual(isIcon, Load(ObjectRecords.Stored(s_storage), id => ObjectRecords.Embed(1, id, "Package", aspect)).DisplayAsIcon);
    }

    [TestMethod]
    [Requirement("FR-PPT-234")]
    [DataRow(0u, OleColorScheme.None)]
    [DataRow(1u, OleColorScheme.Full)]
    [DataRow(2u, OleColorScheme.TextAndBackground)]
    public void ColorFollow_IsKept(uint value, OleColorScheme expected)
    {
        Assert.AreEqual(expected, Load(ObjectRecords.Stored(s_storage), id => ObjectRecords.Embed(1, id, "P", colorFollow: value)).FollowColorScheme);
    }

    [TestMethod]
    [Requirement("FR-PPT-238")]
    [Requirement("FR-PPT-240")]
    [DataRow("MSGraph.Chart.8", 0x04u, "Graph")]
    [DataRow("Excel.Chart.8", 0x0Eu, "ExcelChart")]
    [DataRow("Equation.3", 0x06u, "Equation")]
    [DataRow("Word.Document.8", 0x02u, "WordDocument")]
    [DataRow("Strange.1", 0x77u, null)]
    public void SubType_IsAHintAndTheObjectStaysOle(string progId, uint subType, string? expected)
    {
        OleObjectFrame frame = Load(ObjectRecords.Stored(s_storage), id => ObjectRecords.Embed(1, id, progId, subType: subType));

        Assert.AreEqual(progId, frame.ProgId);
        Assert.AreEqual(expected, OleObjectMapper.GetKind(frame)?.ToString());
        CollectionAssert.AreEqual(s_storage, Data(frame));
    }

    [TestMethod]
    [Requirement("FR-PPT-234")]
    public void MissingObjectAndMissingStorage_KeepThePreview()
    {
        OleObjectFrame first = Load(null, static _ => ObjectRecords.Embed(2, 0, "P"));
        D dangling = Deck(null, static _ => ObjectRecords.Embed(1, 99, "P"));
        OleObjectFrame second = Frame(dangling.Load());

        Assert.IsNotNull(first.Preview);
        Assert.IsNotNull(second.Preview);
        Assert.AreEqual("P", second.ProgId);
        Assert.IsEmpty(Data(second));
        CollectionAssert.Contains(dangling.Codes, "PS2203");
    }

    // ---- damaged and oversized storages ----

    [TestMethod]
    [Requirement("FR-PPT-235")]
    public void DamagedStorage_IsNotDecompressedByTheLoadAndKeepsItsBytes()
    {
        byte[] damaged = [0x78, 0x9C, 0xFF, 0xFF, 0xFF, 0xFF, 1, 2, 3];
        D deck = Deck(PptRecords.Atom(0x1011, [.. PptRecords.U32(5000), .. damaged], 1), static id => ObjectRecords.Embed(1, id, "P"));

        OleObjectFrame frame = Frame(deck.Load());

        CollectionAssert.DoesNotContain(deck.Codes, "PS2210", "The load does not touch the ZLIB stream.");
        CollectionAssert.AreEqual(damaged, Data(frame)[^damaged.Length..]);
        CollectionAssert.Contains(deck.Codes, "PS2210");
    }

    [TestMethod]
    [Requirement("FR-PPT-235")]
    public void OversizedStorage_IsStoppedByTheLimitsBeforeItIsAllocated()
    {
        OleObjectFrame frame = Load(ObjectRecords.Compressed(s_storage, uint.MaxValue), static id => ObjectRecords.Embed(1, id, "P"));

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ((EmbeddedOle)frame.Source).Data.Data);
    }

    [TestMethod]
    [Requirement("FR-PPT-235")]
    public void StorageWithoutASize_IsReported()
    {
        D deck = Deck(PptRecords.Atom(0x1011, [1, 2], 1), static id => ObjectRecords.Embed(1, id, "P"));

        Assert.IsEmpty(Data(Frame(deck.Load())));
        CollectionAssert.Contains(deck.Codes, "PS2204");
    }

    [TestMethod]
    [Requirement("FR-PPT-235")]
    public void StorageThatEndsWithAFlush_IsReadAsPowerPointWritesIt()
    {
        // PowerPoint 16.0 writes no last block and no checksum: the stream ends with an empty stored block.
        byte[] flushed = Flush(s_storage);
        D deck = Deck(PptRecords.Atom(0x1011, [.. PptRecords.U32((uint)s_storage.Length), .. flushed], 1), static id => ObjectRecords.Embed(1, id, "P"));

        CollectionAssert.AreEqual(s_storage, Data(Frame(deck.Load())));
        CollectionAssert.DoesNotContain(deck.Codes, "PS2210");
    }

    [TestMethod]
    [Requirement("FR-PPT-235")]
    public void StorageThatIsCutOff_IsDamaged()
    {
        byte[] whole = BlipRecords.Deflate(s_storage);
        D deck = Deck(
            PptRecords.Atom(0x1011, [.. PptRecords.U32((uint)s_storage.Length), .. whole[..(whole.Length / 2)]], 1), static id => ObjectRecords.Embed(1, id, "P"));

        _ = Data(Frame(deck.Load()));

        CollectionAssert.Contains(deck.Codes, "PS2210");
    }

    // ---- links ----

    [TestMethod]
    [Requirement("FR-PPT-236")]
    [DataRow(1u, true)]
    [DataRow(3u, false)]
    public void Link_HasItsPathAndUpdateMode(uint mode, bool isAutomatic)
    {
        OleObjectFrame frame = Load(ObjectRecords.Compressed(LinkStorage(File(@"C:\data\book.xlsx", null))), id => Link(id, mode));

        Assert.AreEqual(new LinkedOle(new Uri(@"C:\data\book.xlsx"), isAutomatic), frame.Source);
        Assert.AreEqual("Excel.Sheet.12", frame.ProgId);
        Assert.IsNotNull(frame.Preview);
    }

    [TestMethod]
    [Requirement("FR-PPT-236")]
    public void LinkMoniker_ReadsUnicodePathsItemsAndUrls()
    {
        byte[] item = [.. Id(s_item), .. PptRecords.U32(2), .. "!\0"u8, .. PptRecords.U32(9), .. "Sheet1!A\0"u8];
        byte[] url = Encoding.Unicode.GetBytes("https://example.com/a.xlsx\0");

        Assert.AreEqual("C:\\ä€.xlsx", OleLinkMoniker.Read(OleStream(File("C:\\__.xlsx", "C:\\ä€.xlsx"))));
        Assert.AreEqual(
            @"C:\a.xlsx!Sheet1!A", OleLinkMoniker.Read(OleStream([.. Id(s_composite), .. PptRecords.U32(2), .. File(@"C:\a.xlsx", null), .. item])));
        Assert.AreEqual("https://example.com/a.xlsx", OleLinkMoniker.Read(OleStream([.. Id(s_url), .. PptRecords.U32((uint)url.Length), .. url])));
    }

    [TestMethod]
    [Requirement("FR-PPT-236")]
    public void LinkMoniker_DamagedBytes_NeverReadPastTheirEnd()
    {
        byte[] whole = OleStream([.. Id(s_composite), .. PptRecords.U32(uint.MaxValue), .. File(@"C:\a.xlsx", "C:\\b.xlsx")]);
        for (int length = 0; length < whole.Length; length++)
        {
            _ = OleLinkMoniker.Read(whole.AsSpan(0, length));
            byte[] changed = [.. whole];
            changed[length] = 0xFF;
            _ = OleLinkMoniker.Read(changed);
        }

        byte[] nested = [];
        for (int i = 0; i < 100; i++)
        {
            nested = [.. Id(s_composite), .. PptRecords.U32(1), .. nested];
        }

        Assert.IsNull(OleLinkMoniker.Read(OleStream(nested)));
    }

    [TestMethod]
    [Requirement("FR-PPT-236")]
    public void LinkWithoutAReadablePath_KeepsTheStorage()
    {
        byte[] storage = ObjectRecords.Cfb(s_class, ("Other", [1, 2, 3]));

        CollectionAssert.AreEqual(storage, Data(Load(ObjectRecords.Stored(storage), static id => Link(id, 1))));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, Data(Load(ObjectRecords.Stored([1, 2, 3]), static id => Link(id, 1))));
    }

    // ---- PowerPoint ----

    [TestMethod]
    [Requirement("FR-PPT-234")]
    [Requirement("FR-PPT-236")]
    public void RealDeck_HasTheObjectsOfThePowerPointConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-ole");
        using Presentation expected = PptCorpus.Load("ppt-ole-converted");

        string[] left = [.. actual.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Select(Describe)];

        CollectionAssert.AreEqual(expected.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Select(Describe).ToArray(), left);
        Assert.HasCount(5, left);
    }

    private static string Describe(OleObjectFrame frame)
    {
        string source = frame.Source is EmbeddedOle { Data: var data }
            ? data.Kind + " " + data.ClassId + " " + Convert.ToHexString(ObjectRecords.ReadAll(data.OpenNativeData()))
            : frame.Source.ToString();
        return string.Join(
            '|', frame.Name, frame.ProgId, frame.ObjectName, frame.DisplayAsIcon, frame.FollowColorScheme, frame.Preview is not null, source);
    }

    // ---- helpers ----

    private static byte[] Link(uint persistId, uint mode)
    {
        return PptRecords.Container(
            0x0FCE, 0, PptRecords.Atom(0x0FD1, PptRecords.U32(256, mode, 0)), ObjectRecords.ObjectAtom(1, persistId, 1, 1), PptRecords.CString(2, "Excel.Sheet.12"));
    }

    private static byte[] LinkStorage(byte[] moniker)
    {
        return ObjectRecords.Cfb(s_class, ("\u0001Ole", OleStream(moniker)));
    }

    private static byte[] OleStream(byte[] moniker)
    {
        return [.. PptRecords.U32(0x02000001, 1, 1, 0, 0, 0, (uint)moniker.Length), .. moniker];
    }

    private static byte[] Id(Guid id)
    {
        return id.ToByteArray();
    }

    // A file moniker: cAnti, the ANSI path, endServer, version, 20 reserved bytes and the Unicode extension.
    private static byte[] File(string ansi, string? unicode)
    {
        byte[] name = Encoding.Latin1.GetBytes(ansi + "\0");
        byte[] path = Encoding.Unicode.GetBytes(unicode ?? string.Empty);
        byte[] extension = unicode is null ? [] : [.. PptRecords.U32((uint)path.Length), 3, 0, .. path];
        return
        [
            .. Id(s_file), 0, 0, .. PptRecords.U32((uint)name.Length), .. name, 0xFF, 0xFF, 0xAD, 0xDE, .. new byte[20],
            .. PptRecords.U32((uint)extension.Length), .. extension,
        ];
    }

    // A ZLIB stream of one stored block (RFC 1951 3.2.4) and an empty one, neither of which is the last.
    private static byte[] Flush(byte[] data)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(length, (ushort)data.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(length.AsSpan(2), (ushort)~data.Length);
        return [0x78, 0x01, 0, .. length, .. data, 0, 0, 0, 0xFF, 0xFF];
    }
}
