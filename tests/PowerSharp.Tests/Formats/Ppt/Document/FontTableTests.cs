// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="FontTable"/> (T22.03.02, FR-PPT-042, FR-PPT-043, FR-PPT-113): the table order, the character set and the pitch and
/// family hints, the extension by a <c>FontCollection10Container</c>, and the embedded-font blobs that are registered by range and never read.
/// The <c>FontEntityAtom</c> is written field by field (68 bytes: 64 of face name, charset, embedding flags, type flags, pitch and family);
/// the expected values are literals of the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-042")]
[Requirement("FR-PPT-043")]
[Requirement("FR-PPT-113")]
public sealed class FontTableTests
{
    private const ushort FontCollectionType = 0x07D5;
    private const ushort FontCollection10Type = 0x07D6;
    private const ushort FontEntityAtomType = 0x0FB7;
    private const ushort FontEmbedDataBlobType = 0x0FB8;

    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly string[] s_skippedBlobCodes = ["PS2204", "PS2206", "PS2206", "PS2204"];
    private static readonly string[] s_ps2204Twice = ["PS2204", "PS2204"];
    private static readonly byte[] s_damage = [0x00, 0xFF];

    private static byte[] Entity(string name, byte charSet, byte pitchAndFamily, byte embedFlags = 0, byte typeFlags = 0, ushort instance = 0, int length = 68)
    {
        byte[] body = new byte[length];
        byte[] chars = Encoding.Unicode.GetBytes(name);
        Array.Copy(chars, body, Math.Min(chars.Length, Math.Min(64, length)));
        if (length > 64)
        {
            body[64] = charSet;
        }

        if (length > 65)
        {
            body[65] = embedFlags;
        }

        if (length > 66)
        {
            body[66] = typeFlags;
        }

        if (length > 67)
        {
            body[67] = pitchAndFamily;
        }

        return PptRecords.Atom(FontEntityAtomType, body, instance);
    }

    private static byte[] EmbedBlob(ushort instance, byte[] data)
    {
        return PptRecords.Atom(FontEmbedDataBlobType, data, instance);
    }

    private static byte[] Collection(params byte[][] children)
    {
        return PptRecords.Container(FontCollectionType, 0, children);
    }

    private static byte[] Collection10(params byte[][] children)
    {
        return PptRecords.Container(FontCollection10Type, 0, children);
    }

    private static PptDocumentFile WithEnvironment(params byte[][] environmentChildren)
    {
        return new PptDocumentFile(PptRecords.Container(PptRecords.DocumentType, 0, PptRecords.Container(PptRecords.EnvironmentType, 0, environmentChildren)));
    }

    private static FontTable Read(PptDocumentFile file)
    {
        Assert.IsTrue(DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info));
        return info!.Fonts;
    }

    // ---- Table order and hints (FR-PPT-042, FR-PPT-113) ----

    [TestMethod]
    public void Read_BuildsTheTableInTheOrderOfTheFileWithTheHints()
    {
        // lfPitchAndFamily 0x22 is variable pitch (2) and FF_SWISS (0x20); 0x31 is fixed pitch (1) and FF_MODERN (0x30); 0x12 is FF_ROMAN (0x10) and variable.
        PptDocumentFile file = WithEnvironment(Collection(
            Entity("Arial", 0, 0x22, typeFlags: 0x04, instance: 0),
            Entity("MS Gothic", 128, 0x31, typeFlags: 0x04, instance: 1),
            Entity("Symbol", 2, 0x12, embedFlags: 0x01, typeFlags: 0x0C, instance: 2)));

        FontTable table = Read(file);

        Assert.AreEqual(3, table.Count);
        Assert.AreEqual("Arial", table[0].FaceName);
        Assert.AreEqual((byte)0, table[0].CharSet);
        Assert.AreEqual((byte)0x22, table[0].PitchAndFamily);
        Assert.AreEqual((byte)2, table[0].Pitch);
        Assert.AreEqual((byte)0x20, table[0].Family);
        Assert.IsTrue(table[0].TrueTypeFont);
        Assert.IsFalse(table[0].NoFontSubstitution);
        Assert.IsFalse(table[0].EmbedSubsetted);
        Assert.AreEqual("MS Gothic", table[1].FaceName);
        Assert.AreEqual((byte)128, table[1].CharSet);
        Assert.AreEqual((byte)1, table[1].Pitch);
        Assert.AreEqual((byte)0x30, table[1].Family);
        Assert.AreEqual("Symbol", table[2].FaceName);
        Assert.AreEqual((byte)2, table[2].CharSet);
        Assert.AreEqual((byte)0x10, table[2].Family);
        Assert.IsTrue(table[2].EmbedSubsetted);
        Assert.IsTrue(table[2].TrueTypeFont);
        Assert.IsTrue(table[2].NoFontSubstitution);
        Assert.IsFalse(table[2].RasterFont);
        Assert.AreEqual((ushort)2, table[2].RecordInstance);
        for (int i = 0; i < table.Count; i++)
        {
            Assert.AreEqual(i, table[i].Index);
            Assert.IsFalse(table[i].FromCollection10);
        }

        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void ToTextFont_CarriesTheCharacterSetAndThePitchAndFamilyAsHints()
    {
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22), Entity("SimSun", 134, 0x11)));

        FontTable table = Read(file);

        TextFont arial = table.GetTypeface(0)!;
        Assert.AreEqual("Arial", arial.Typeface);
        Assert.AreEqual((byte)0x22, arial.PitchFamily);
        Assert.AreEqual((byte)0, arial.Charset, "A charset of 0 is carried as declared.");
        TextFont simSun = table.GetTypeface(1)!;
        Assert.AreEqual((byte)0x11, simSun.PitchFamily);
        Assert.AreEqual((byte)134, simSun.Charset);
        Assert.IsNull(table.GetTypeface(2));
        Assert.IsNull(table.GetTypeface(-1));
    }

    [TestMethod]
    public void TryFind_FindsAFaceNameWithoutRegardToCase()
    {
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22), Entity("Times New Roman", 0, 0x12)));

        FontTable table = Read(file);

        Assert.IsTrue(table.TryFind("TIMES new roman", out FontEntry? found));
        Assert.AreEqual(1, found!.Index);
        Assert.IsFalse(table.TryFind("Calibri", out _));
    }

    [TestMethod]
    public void Read_TakesTheFaceNameUpToTheFirstNulAndAllThirtyTwoCharactersWithoutOne()
    {
        string full = new('x', 32);
        byte[] withGarbage = Entity("Cambria", 0, 0);
        // After the terminator of "Cambria" (7 characters, NUL at byte 14) the rest of the 64 bytes is garbage that must be ignored.
        withGarbage[8 + 20] = (byte)'Z';
        PptDocumentFile file = WithEnvironment(Collection(Entity(full, 0, 0), withGarbage, Entity(string.Empty, 0, 0)));

        FontTable table = Read(file);

        Assert.AreEqual(full, table[0].FaceName);
        Assert.AreEqual("Cambria", table[1].FaceName);
        Assert.AreEqual(string.Empty, table[2].FaceName);
    }

    // ---- FontCollection10Container extends the table (FR-PPT-042) ----

    [TestMethod]
    public void Read_AFontCollection10ExtendsTheTable()
    {
        PptDocumentFile file = WithEnvironment(
            Collection(Entity("Arial", 0, 0x22), Entity("Verdana", 0, 0x22)),
            Collection10(Entity("Segoe UI", 0, 0x22)));

        FontTable table = Read(file);

        Assert.AreEqual(3, table.Count);
        Assert.AreEqual("Verdana", table[1].FaceName);
        Assert.AreEqual("Segoe UI", table[2].FaceName);
        Assert.IsFalse(table[1].FromCollection10);
        Assert.IsTrue(table[2].FromCollection10);
        Assert.AreEqual(2, table[2].Index);
    }

    [TestMethod]
    public void Read_ACollectionThatIsAChildOfTheDocumentContainerIsReadToo()
    {
        var file = new PptDocumentFile(PptRecords.Container(PptRecords.DocumentType, 0, Collection(Entity("Arial", 0, 0x22))));

        Assert.AreEqual("Arial", Read(file)[0].FaceName);
    }

    [TestMethod]
    public void Read_ASecondCollectionIsIgnoredAndReported()
    {
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22)), Collection(Entity("Other", 0, 0)));

        FontTable table = Read(file);

        Assert.AreEqual(1, table.Count);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_ADocumentWithoutAFontCollectionHasAnEmptyTable()
    {
        FontTable table = Read(WithEnvironment());

        Assert.AreEqual(0, table.Count);
        Assert.IsFalse(table.TryGet(0, out _));
    }

    // ---- Embedded fonts: registered by range, never read (FR-PPT-043) ----

    [TestMethod]
    public void Read_RegistersTheEmbeddedBlobsByStyleWithoutReadingThem()
    {
        // The payloads are bytes that no font codec could decode, so a table that decoded them could not have been built.
        byte[] regular = [0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3];
        byte[] bold = [9, 8, 7, 6, 5];
        byte[] italic = [0x11, 0x22];
        byte[] boldItalic = [0x77];
        PptDocumentFile file = WithEnvironment(Collection(
            Entity("Arial", 0, 0x22),
            EmbedBlob(0, regular),
            EmbedBlob(1, bold),
            EmbedBlob(2, italic),
            EmbedBlob(3, boldItalic),
            Entity("Verdana", 0, 0x22),
            EmbedBlob(1, bold)));

        FontTable table = Read(file);

        FontEntry arial = table[0];
        Assert.AreEqual(4, arial.EmbeddedBlobs.Count);
        (EmbeddedFontStyle Style, byte[] Data)[] expected =
        [
            (EmbeddedFontStyle.Regular, regular),
            (EmbeddedFontStyle.Bold, bold),
            (EmbeddedFontStyle.Italic, italic),
            (EmbeddedFontStyle.BoldItalic, boldItalic),
        ];
        foreach ((EmbeddedFontStyle style, byte[] data) in expected)
        {
            Assert.IsTrue(arial.TryGetEmbedded(style, out EmbeddedFontBlob? blob), style.ToString());
            Assert.AreEqual(data.Length, blob!.Range.Length);
            CollectionAssert.AreEqual(data, file.Stream.AsSpan((int)blob.Range.Offset, data.Length).ToArray(), style.ToString());
        }

        Assert.AreEqual(1, table[1].EmbeddedBlobs.Count);
        Assert.AreEqual(EmbeddedFontStyle.Bold, table[1].EmbeddedBlobs[0].Style);
        Assert.IsFalse(table[1].TryGetEmbedded(EmbeddedFontStyle.Regular, out _));
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void RegisterEmbeddedFonts_AddsTheRangesToTheBlobStoreWithoutCopyingThem()
    {
        byte[] regular = new byte[100_000];
        new Random(7).NextBytes(regular);
        byte[] bold = [1, 2, 3, 4];
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22), EmbedBlob(0, regular), EmbedBlob(1, bold)));
        FontTable table = Read(file);
        int opened = 0;
        using var store = new BlobStore();

        IReadOnlyList<RegisteredEmbeddedFont> registered = table.RegisterEmbeddedFonts(
            store,
            () =>
            {
                opened++;
                return file.Open();
            });

        Assert.AreEqual(2, registered.Count);
        Assert.AreEqual(0, registered[0].FontIndex);
        Assert.AreEqual(EmbeddedFontStyle.Regular, registered[0].Style);
        Assert.AreEqual(new BlobId(SHA256.HashData(regular)), registered[0].Blob);
        Assert.AreEqual(EmbeddedFontStyle.Bold, registered[1].Style);
        Assert.AreEqual(new BlobId(SHA256.HashData(bold)), registered[1].Blob);
        Assert.IsTrue(opened > 0);
        Assert.AreEqual(0L, store.MemoryBytes, "The fonts stay in the PowerPoint Document stream.");
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsTrue(store.TryGetBackingKind(registered[0].Blob, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        using Stream read = store.Get(registered[0].Blob).OpenRead();
        byte[] back = new byte[regular.Length];
        read.ReadExactly(back);
        CollectionAssert.AreEqual(regular, back);
    }

    [TestMethod]
    public void Register_WithAKnownIdReadsNoByteOfTheFont()
    {
        byte[] data = [1, 2, 3, 4, 5, 6];
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22), EmbedBlob(2, data)));
        FontTable table = Read(file);
        EmbeddedFontBlob blob = table[0].EmbeddedBlobs.Single();
        var id = new BlobId(SHA256.HashData(data));
        using var store = new BlobStore();

        BlobId registered = blob.Register(store, id, file.Open);

        Assert.AreEqual(id, registered);
        Assert.AreEqual(0L, store.Metrics.TotalBytesRead, "Registering a blob with a known id reads nothing.");
        Assert.AreEqual(0L, store.Metrics.TotalReadOperations);
        Assert.AreEqual((long)data.Length, store.Get(id).Length);
    }

    [TestMethod]
    public void Read_SkipsEmbeddedBlobsThatCannotBeKeyedAndReportsThem()
    {
        PptDocumentFile file = WithEnvironment(Collection(
            EmbedBlob(0, [1, 2, 3]),
            Entity("Arial", 0, 0x22),
            EmbedBlob(4, [1, 2, 3]),
            EmbedBlob(0, [4, 5, 6]),
            EmbedBlob(0, [7, 8, 9]),
            EmbedBlob(1, [])));

        FontTable table = Read(file);

        FontEntry arial = table[0];
        Assert.AreEqual(1, arial.EmbeddedBlobs.Count, "The blob before the entity atom, the instance 4, the repeated regular and the empty one are skipped.");
        CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, file.Stream.AsSpan((int)arial.EmbeddedBlobs[0].Range.Offset, 3).ToArray());
        CollectionAssert.AreEqual(s_skippedBlobCodes, file.Codes);
    }

    // ---- Damaged atoms ----

    [TestMethod]
    public void Read_AnEntityAtomShorterThanItsFieldsIsSkippedAndItsBlobsWithIt()
    {
        PptDocumentFile file = WithEnvironment(Collection(
            Entity("Arial", 0, 0x22),
            Entity("Short", 0, 0, length: 60),
            EmbedBlob(0, [1, 2, 3]),
            Entity("Verdana", 0, 0x22)));

        FontTable table = Read(file);

        Assert.AreEqual(2, table.Count);
        Assert.AreEqual("Verdana", table[1].FaceName);
        Assert.AreEqual(0, table[0].EmbeddedBlobs.Count, "The blob that followed the skipped atom is not given to the entry before it.");
        CollectionAssert.AreEqual(s_ps2204Twice, file.Codes);
    }

    [TestMethod]
    public void Read_AnEntityAtomWithAnotherVersionIsReadAndReported()
    {
        byte[] atom = Entity("Arial", 0, 0x22);
        atom[0] = 0x02;
        PptDocumentFile file = WithEnvironment(Collection(atom));

        FontTable table = Read(file);

        Assert.AreEqual("Arial", table[0].FaceName);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_AnOverlongEntityAtomIsAcceptedWithItsFirst68Bytes()
    {
        PptDocumentFile file = WithEnvironment(Collection(Entity("Arial", 0, 0x22, length: 80)));

        Assert.AreEqual("Arial", Read(file)[0].FaceName);
        CollectionAssert.AreEqual(Array.Empty<string>(), file.Codes);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheEnvironment()
    {
        byte[] environment = PptRecords.Container(
            PptRecords.EnvironmentType,
            0,
            Collection(Entity("Arial", 0, 0x22), EmbedBlob(0, [1, 2, 3, 4]), EmbedBlob(2, [5, 6])),
            Collection10(Entity("Segoe UI", 0, 0x22)));
        byte[] document = PptRecords.Container(PptRecords.DocumentType, 0, environment);

        for (int i = 8; i < document.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])document.Clone();
                copy[i] = value;
                var file = new PptDocumentFile(copy);
                if (DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info))
                {
                    foreach (FontEntry entry in info!.Fonts.Entries)
                    {
                        Assert.IsNotNull(entry.FaceName);
                        foreach (EmbeddedFontBlob blob in entry.EmbeddedBlobs)
                        {
                            Assert.IsTrue(blob.Range.Offset >= 0 && blob.Range.EndOffset <= file.Stream.Length, "A range never leaves the stream.");
                        }
                    }
                }
            }
        }
    }
}
