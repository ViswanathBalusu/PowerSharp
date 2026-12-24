// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The font index and Unicode coverage (T12.02.03, FR-LYT-044, FR-LYT-046): every facts of a face that FR-LYT-044 lists, indexing a
/// folder (files, subfolders, a collection, a WOFF file, files that are not fonts), the order of the faces, memory and document fonts
/// indexed on registration and deduplicated by content, and coverage that is computed lazily from <c>cmap</c>. Small fonts are built
/// byte by byte with cmaps whose code points the test states itself; the bundled test fonts (never system fonts, FR-TST-005) are read
/// independently from their raw tables.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontIndexTests
{
    // The fixture: glyph 0 empty, glyph 1 a triangle, glyph 2 a square, glyph 3 a bar; 1000 units per em.
    private static readonly int[] s_advances = [300, 520, 610, 700];
    private static readonly (int X, int Y)[][] s_contours =
    [
        [],
        [(0, 0), (250, 700), (500, 0)],
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(50, 0), (50, 200), (150, 200), (150, 0)],
    ];

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ps-fontindex-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A temporary folder that stays behind is harmless.
        }
    }

    // ------------------------------------------------------------------ the facts of a face

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Entry_RecordsNamesStyleOutlinesPermissionsAndMetricsOfAFace()
    {
        byte[] data = Font(
            "Alpha Sans",
            "Bold Italic",
            weight: 700,
            width: 3,
            selection: 0x21,
            macStyle: 3,
            names:
            [
                (3, 1, 0x409, 16, "Alpha"),
                (3, 1, 0x409, 17, "Black Italic"),
                (3, 1, 0x409, 21, "Alpha WWS"),
            ]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.AreEqual(1, builder.AddMemoryFont(data, "alpha.ttf"));
        FontIndexEntry entry = Assert.ContainsSingle(builder.Build().Entries);

        Assert.AreEqual("Alpha Sans", entry.FamilyName);
        Assert.AreEqual("Alpha", entry.TypographicFamilyName);
        Assert.AreEqual("Bold Italic", entry.SubfamilyName);
        Assert.AreEqual("Alpha Sans Bold Italic", entry.FullName);
        Assert.AreEqual("AlphaSans-BoldItalic", entry.PostScriptName);
        Assert.AreEqual("Alpha WWS", entry.GetName(21));
        Assert.AreEqual("Black Italic", entry.GetName(17));
        Assert.IsNull(entry.GetName(99));
        Assert.AreEqual(700, entry.Weight);
        Assert.AreEqual(FontFaceStretch.Condensed, entry.Stretch);
        Assert.AreEqual(FontFaceStyle.Italic, entry.Slope);
        Assert.IsTrue(entry.IsBold);
        Assert.IsTrue(entry.IsItalic);
        Assert.AreEqual(FontOutlineFormat.TrueType, entry.OutlineFormat);
        Assert.AreEqual(FontEmbeddingPermissions.PreviewAndPrint | FontEmbeddingPermissions.NoSubsetting, entry.EmbeddingPermissions);
        Assert.IsFalse(entry.IsSymbolFont);
        Assert.AreEqual(1000, entry.UnitsPerEm);
        Assert.AreEqual(4, entry.GlyphCount);
        Assert.IsFalse(entry.HasMathTable);
        Assert.AreEqual(ColorGlyphFormats.None, entry.ColorFormats);
        Assert.AreEqual(FontIndexOrigin.Memory, entry.Origin);
        Assert.AreEqual("alpha.ttf", entry.Location);
        Assert.AreEqual(0, entry.FaceIndex);
        Assert.AreEqual(data.Length, entry.FileSize);
        Assert.IsNull(entry.LastWriteTimeUtc);
        Assert.HasCount(4 + 3, entry.Names, "The four base names and the three extra ones are all listed.");
        Assert.IsTrue(entry.Names.Any(static n => n is { NameId: 16, PlatformId: 3, LanguageId: 0x409 } && n.Value == "Alpha"));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Entry_ObliqueAndRegularFaces_KeepTheirSlope()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);
        builder.AddMemoryFont(Font("Slant", "Oblique", selection: 0x240), "oblique");
        builder.AddMemoryFont(Font("Upright", "Regular", selection: 0x40), "regular");

        FontIndex index = builder.Build();

        Assert.AreEqual(FontFaceStyle.Oblique, index.Entries[0].Slope);
        Assert.IsFalse(index.Entries[0].IsItalic);
        Assert.AreEqual(FontFaceStyle.Normal, index.Entries[1].Slope);
        Assert.IsFalse(index.Entries[1].IsBold);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void GetName_PrefersWindowsEnglishThenWindowsThenUnicodeThenMacintosh()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);
        builder.AddMemoryFont(Font("N1", names: [(1, 0, 0, 21, "mac"), (0, 3, 0, 21, "unicode"), (3, 1, 0x407, 21, "windows de"), (3, 1, 0x409, 21, "windows us")]), "n1");
        builder.AddMemoryFont(Font("N2", names: [(1, 0, 0, 21, "mac"), (0, 3, 0, 21, "unicode"), (3, 1, 0x407, 21, "windows de")]), "n2");
        builder.AddMemoryFont(Font("N3", names: [(1, 0, 0, 21, "mac"), (0, 3, 0, 21, "unicode")]), "n3");
        builder.AddMemoryFont(Font("N4", names: [(1, 0, 0, 21, "mac")]), "n4");
        builder.AddMemoryFont(Font("N5", names: [(3, 1, 0x409, 21, "  ")]), "n5");

        string?[] names = [.. builder.Build().Entries.Select(static e => e.GetName(21))];

        string?[] expected1 = ["windows us", "windows de", "unicode", "mac", null];

        CollectionAssert.AreEqual(expected1, names);
    }

    // ------------------------------------------------------------------ indexing a folder

    [TestMethod]
    [Requirement("FR-LYT-044")]
    [Requirement("FR-LYT-040")]
    public void Create_Folder_IndexesEveryFaceWithItsFileFacts()
    {
        string regular = WriteFont("fonts/a.ttf", Font("Folder Family", "Regular"));
        string bold = WriteFont("fonts/sub/deeper/b.TTF", Font("Folder Family", "Bold", weight: 700, selection: 0x20, macStyle: 1));
        string collection = WriteFile(
            "fonts/c.ttc",
            SfntTestFonts.Collection(1, [CollectionFace("Collection One"), CollectionFace("Collection Two")]));
        File.WriteAllText(Path.Combine(_root, "fonts", "notes.txt"), "not a font");
        File.SetLastWriteTimeUtc(regular, new DateTime(2024, 3, 4, 5, 6, 7, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(bold, new DateTime(2023, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(collection, new DateTime(2022, 9, 8, 7, 6, 5, DateTimeKind.Utc));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var index = FontIndex.Create(Sources(folders: [Path.Combine(_root, "fonts")]), reporter, Host(FontHostPlatform.None));

        Assert.AreEqual(4, index.Count);
        // Ordinal order of the paths: a.ttf, c.ttc (two faces), then sub\deeper\b.TTF.
        string[] expectedOrder = [regular, collection, collection, bold];
        CollectionAssert.AreEqual(expectedOrder, index.Entries.Select(static e => e.Location).ToArray());
        int[] expected2 = [0, 0, 1, 0];
        CollectionAssert.AreEqual(expected2, index.Entries.Select(static e => e.FaceIndex).ToArray());
        string[] expected3 = ["Folder Family", "Collection One", "Collection Two", "Folder Family"];
        CollectionAssert.AreEqual(expected3, index.Entries.Select(static e => e.FamilyName).ToArray());
        Assert.IsTrue(index.Entries.All(static e => e.Origin == FontIndexOrigin.CallerFile));
        Assert.AreEqual(new FileInfo(regular).Length, index.Entries[0].FileSize);
        Assert.AreEqual(new FileInfo(collection).Length, index.Entries[1].FileSize);
        Assert.AreEqual(new FileInfo(collection).Length, index.Entries[2].FileSize);
        Assert.AreEqual(new FileInfo(bold).Length, index.Entries[3].FileSize);
        Assert.AreEqual((DateTime?)new DateTime(2024, 3, 4, 5, 6, 7, DateTimeKind.Utc), index.Entries[0].LastWriteTimeUtc);
        Assert.AreEqual((DateTime?)new DateTime(2022, 9, 8, 7, 6, 5, DateTimeKind.Utc), index.Entries[1].LastWriteTimeUtc);
        Assert.AreEqual((DateTime?)new DateTime(2022, 9, 8, 7, 6, 5, DateTimeKind.Utc), index.Entries[2].LastWriteTimeUtc);
        Assert.AreEqual((DateTime?)new DateTime(2023, 1, 2, 3, 4, 5, DateTimeKind.Utc), index.Entries[3].LastWriteTimeUtc);
        Assert.AreEqual(700, index.Entries[3].Weight);
        Assert.IsTrue(index.Entries[3].IsBold);
        Assert.IsFalse(index.Entries[0].IsBold);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Create_WoffFile_IndexesTheFontItWraps()
    {
        byte[] sfnt = Font("Wrapped", "Regular");
        string woff = WriteFile("woff/w.woff", WoffCodec.Encode(sfnt));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var index = FontIndex.Create(Sources(files: [woff]), reporter, Host(FontHostPlatform.None));

        FontIndexEntry entry = Assert.ContainsSingle(index.Entries);
        Assert.AreEqual("Wrapped", entry.FamilyName);
        Assert.AreEqual(new FileInfo(woff).Length, entry.FileSize);
        int[] expected4 = [65, 66, 67];
        CollectionAssert.AreEqual(expected4, CodePoints(entry.Coverage));
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    [Requirement("FR-LYT-044")]
    public void Create_FileThatIsNotAFont_IsSkippedWithPs1201AndTheOthersAreIndexed()
    {
        string good = WriteFont("mixed/good.ttf", Font("Good", "Regular"));
        WriteFile("mixed/garbage.ttf", Enumerable.Range(0, 300).Select(static i => (byte)(i * 7)).ToArray());
        WriteFile("mixed/empty.otf", []);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var index = FontIndex.Create(Sources(folders: [Path.Combine(_root, "mixed")]), reporter, Host(FontHostPlatform.None));

        FontIndexEntry entry = Assert.ContainsSingle(index.Entries);
        Assert.AreEqual(good, entry.Location);
        Assert.AreEqual(2, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Create_CallerFilesBeforeSystemFolders_EachInOrdinalPathOrder()
    {
        string callerB = WriteFont("caller/b.ttf", Font("Caller B"));
        string callerA = WriteFont("caller/a.ttf", Font("Caller A"));
        string system2 = WriteFont("system/z.ttf", Font("System Z"));
        string system1 = WriteFont("system/m.ttf", Font("System M"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        SystemFontEnvironment host = Host(FontHostPlatform.Windows, fonts: Path.Combine(_root, "system"));

        var index = FontIndex.Create(new FontSources { Files = [callerB, callerA], IncludeSystemFonts = true }, reporter, host);

        string[] expected5 = [callerA, callerB, system1, system2];

        CollectionAssert.AreEqual(expected5, index.Entries.Select(static e => e.Location).ToArray());
        CollectionAssert.AreEqual(
            new[] { FontIndexOrigin.CallerFile, FontIndexOrigin.CallerFile, FontIndexOrigin.System, FontIndexOrigin.System },
            index.Entries.Select(static e => e.Origin).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-050")]
    public void Create_HostWithoutSystemFonts_ReportsPs1216AndIndexesTheRest()
    {
        string file = WriteFont("only.ttf", Font("Only"));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var index = FontIndex.Create(new FontSources { Files = [file], IncludeSystemFonts = true }, reporter, Host(FontHostPlatform.None));

        Assert.AreEqual(1, index.Count);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1216").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void Create_CancelledToken_Throws()
    {
        WriteFont("c/a.ttf", Font("A"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => FontIndex.Create(Sources(folders: [Path.Combine(_root, "c")]), reporter, Host(FontHostPlatform.None), cancellationToken: cancelled.Token));
        Assert.ThrowsExactly<OperationCanceledException>(() => new FontIndexBuilder(reporter).AddFiles([new FontFileEntry(Path.Combine(_root, "c", "a.ttf"), 1, DateTime.UtcNow, false)], cancelled.Token));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Create_ArgumentsAreChecked()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        Assert.ThrowsExactly<ArgumentNullException>(() => FontIndex.Create(null!, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontIndex.Create(new FontSources(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontIndexBuilder(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontIndexBuilder(reporter).AddFiles(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontIndexBuilder(reporter).AddFace(null!, FontIndexOrigin.Memory));
        Assert.ThrowsExactly<ArgumentNullException>(() => CoverageIndex.Create(null!));
        Assert.IsEmpty(FontIndex.Empty.Entries);
    }

    // ------------------------------------------------------------------ opening a face again

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void OpenFace_OfAFileEntry_ReadsTheSameFaceAgainAndTheRightMemberOfACollection()
    {
        string collection = WriteFile("open/c.ttc", SfntTestFonts.Collection(1, [CollectionFace("First Face"), CollectionFace("Second Face")]));
        string single = WriteFont("open/s.ttf", Font("Single"));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var index = FontIndex.Create(Sources(folders: [Path.Combine(_root, "open")]), reporter, Host(FontHostPlatform.None));

        FontFace first = index.Entries[0].OpenFace()!;
        FontFace second = index.Entries[1].OpenFace()!;
        FontFace one = index.Entries[2].OpenFace()!;

        Assert.AreEqual(collection, index.Entries[0].Location);
        Assert.AreEqual("First Face", first.FamilyName);
        Assert.AreEqual(0, first.Id.FaceIndex);
        Assert.AreEqual("Second Face", second.FamilyName);
        Assert.AreEqual(1, second.Id.FaceIndex);
        Assert.AreEqual("Single", one.FamilyName);
        Assert.AreEqual(single, one.Id.Source);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void OpenFace_AfterTheFileChanged_ReturnsNullWithPs1201AndKeepsTheFacts()
    {
        string path = WriteFont("changed/x.ttf", Font("Changing"));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var index = FontIndex.Create(Sources(files: [path]), reporter, Host(FontHostPlatform.None));
        FontIndexEntry entry = Assert.ContainsSingle(index.Entries);
        Assert.IsNotNull(entry.OpenFace());

        File.WriteAllBytes(path, [.. File.ReadAllBytes(path), 0, 0, 0, 0]);

        Assert.IsNull(entry.OpenFace());
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        Assert.AreEqual("Changing", entry.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-410")]
    public void FontFileBlob_HashesTheFileOnceUntilItIsWritten()
    {
        byte[] first = Font("Hashed");
        byte[] second = Font("Hushed");
        Assert.HasCount(first.Length, second);
        string path = WriteFont("hash/a.ttf", first);
        var hash = new FontFileHash();

        CollectionAssert.AreEqual(SHA256.HashData(first), new FontFileBlob(path, first.Length, hash).ComputeSha256());
        CollectionAssert.AreEqual(SHA256.HashData(first), new FontFileBlob(path, first.Length, hash).ComputeSha256());
        Assert.AreEqual(1, hash.Computations);

        File.WriteAllBytes(path, second);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(2));
        CollectionAssert.AreEqual(SHA256.HashData(second), new FontFileBlob(path, first.Length, hash).ComputeSha256());
        Assert.AreEqual(2, hash.Computations);
    }

    [TestMethod]
    [Requirement("FR-LYT-410")]
    public void OpenFace_OfAFileEntryAgain_KeepsTheHashOfTheFile()
    {
        string path = WriteFont("again/a.ttf", Font("Again"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        FontIndexEntry entry = Assert.ContainsSingle(FontIndex.Create(Sources(files: [path]), reporter, Host(FontHostPlatform.None)).Entries);

        FontFace first = entry.OpenFace()!;
        FontFace again = entry.OpenFace()!;

        Assert.AreNotSame(first, again);
        Assert.IsTrue(first.Id.ContentHash == again.Id.ContentHash, "Both spans are over one array, so the file was hashed once.");
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void FontFileBlob_IsReadByRangeAndNeverResident()
    {
        byte[] data = Font("Blob");
        string path = WriteFile("blob/b.ttf", data);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        var blob = new FontFileBlob(path, data.Length);
        var source = TableSource.FromBlob(blob, reporter, path);

        Assert.AreEqual(data.Length, blob.Length);
        Assert.IsFalse(source.IsResident);
        Assert.IsTrue(source.TryRead(0, 4, out ReadOnlyMemory<byte> head));
        CollectionAssert.AreEqual(data[..4], head.ToArray());
        using (Stream stream = blob.OpenRead())
        {
            Assert.AreEqual(data.Length, stream.Length);
        }

        Assert.ThrowsExactly<IOException>(() => new FontFileBlob(path, data.Length + 1).OpenRead());
        Assert.ThrowsExactly<FileNotFoundException>(() => new FontFileBlob(path + ".missing", 1).OpenRead());
    }

    /// <summary>Indexing holds each file open, because opening it for each of its tables made the first use of the fonts of a host take seconds.</summary>
    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void FontFileBlob_HeldOpen_ReadsWithTheSameHandleUntilItIsReleased()
    {
        byte[] data = Font("Held");
        string path = WriteFile("blob/held.ttf", data);
        var blob = new FontFileBlob(path, data.Length);
        byte[] range = new byte[8];

        using (blob.Hold())
        {
            blob.Read(4, range);
            CollectionAssert.AreEqual(data[4..12], range);
            _ = Assert.ThrowsExactly<EndOfStreamException>(() => blob.Read(data.Length - 4, range));
        }

        blob.Read(0, range);
        CollectionAssert.AreEqual(data[..8], range);
        File.Delete(path);
        _ = Assert.ThrowsExactly<FileNotFoundException>(() => blob.Read(0, range));
        _ = Assert.ThrowsExactly<FileNotFoundException>(blob.Hold);
    }

    // ------------------------------------------------------------------ memory and document fonts

    [TestMethod]
    [Requirement("FR-LYT-046")]
    public void Builder_MemoryAndDocumentFonts_AreIndexedOnRegistrationAndDeduplicatedByContent()
    {
        byte[] alpha = Font("Alpha");
        byte[] beta = Font("Beta");
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.AreEqual(1, builder.AddMemoryFont(alpha, "first"));
        Assert.AreEqual(1, builder.Count, "The face is indexed as soon as it is registered.");
        Assert.AreEqual(0, builder.AddMemoryFont(alpha.ToArray(), "copy of first"), "Equal content under another name is the same face.");
        Assert.AreEqual(0, builder.AddDocumentFont(alpha, "document copy"), "A document font equal to a memory font is not indexed twice.");
        Assert.AreEqual(1, builder.AddDocumentFont(beta, "document beta"));
        Assert.AreEqual(0, builder.AddMemoryFont(beta, "memory beta"));
        Assert.AreEqual(2, builder.Count);

        FontIndex index = builder.Build();

        string[] expected6 = ["document beta", "first"];

        CollectionAssert.AreEqual(expected6, index.Entries.Select(static e => e.Location).ToArray());
        FontIndexOrigin[] expected7 = [FontIndexOrigin.Document, FontIndexOrigin.Memory];
        CollectionAssert.AreEqual(expected7, index.Entries.Select(static e => e.Origin).ToArray());
        Assert.AreEqual(alpha.Length, index.Entries[1].FileSize);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-046")]
    public void Builder_SameFontDataWithAnotherContent_IsAnotherFace()
    {
        byte[] alpha = Font("Alpha");
        byte[] changed = Font("Alpha", weight: 500);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.AreEqual(1, builder.AddMemoryFont(alpha, "a"));
        Assert.AreEqual(1, builder.AddMemoryFont(changed, "b"));

        Assert.AreEqual(2, builder.Build().Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-046")]
    public void Builder_CollectionsInMemory_AreDeduplicatedFacePerFace()
    {
        byte[] collection = SfntTestFonts.Collection(1, [CollectionFace("Member One"), CollectionFace("Member Two")]);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.AreEqual(2, builder.AddMemoryFont(collection, "ttc"));
        Assert.AreEqual(0, builder.AddMemoryFont(collection.ToArray(), "ttc again"));
        Assert.AreEqual(0, builder.AddDocumentFont(collection, "ttc as document"));

        FontIndex index = builder.Build();

        Assert.AreEqual(2, index.Count);
        int[] expected8 = [0, 1];
        CollectionAssert.AreEqual(expected8, index.Entries.Select(static e => e.FaceIndex).ToArray());
        Assert.IsTrue(index.Entries.All(static e => e.Location == "ttc"));
        Assert.AreEqual("Member Two", index.Entries[1].OpenFace()!.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-046")]
    public void Builder_FacesThatAreAlreadyLoaded_AreDeduplicatedToo()
    {
        byte[] data = Font("Loaded");
        FontFace face = FontFace.Load(data, new FontLoadOptions { SourceName = "loaded.ttf" })[0];
        FontFace same = FontFace.Load(data.ToArray())[0];
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.IsTrue(builder.AddFace(face, FontIndexOrigin.Document));
        Assert.IsFalse(builder.AddFace(same, FontIndexOrigin.Document));
        Assert.IsFalse(builder.AddFace(face, FontIndexOrigin.Memory));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AddFace(face, FontIndexOrigin.System));

        FontIndexEntry entry = Assert.ContainsSingle(builder.Build().Entries);
        Assert.AreEqual("loaded.ttf", entry.Location);
        Assert.AreEqual(data.Length, entry.FileSize);
        Assert.AreSame(face, entry.OpenFace());
    }

    [TestMethod]
    [Requirement("FR-LYT-046")]
    public void Builder_MemoryFontThatIsNotAFont_IsSkippedWithPs1201()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);

        Assert.AreEqual(0, builder.AddMemoryFont(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, "junk"));
        Assert.AreEqual(0, builder.AddDocumentFont(Array.Empty<byte>(), "empty"));

        Assert.AreEqual(0, builder.Count);
        Assert.AreEqual(2, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        Assert.AreSame(FontIndex.Empty, builder.Build());
    }

    [TestMethod]
    [Requirement("FR-LYT-046")]
    [Requirement("FR-LYT-040")]
    public void Create_MemoryFontsOfTheSources_AreIndexedInOrderAndDeduplicated()
    {
        byte[] alpha = Font("Alpha");
        byte[] beta = Font("Beta");
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var sources = new FontSources { MemoryFonts = [beta, alpha, beta.ToArray()], IncludeSystemFonts = false };

        var index = FontIndex.Create(sources, reporter, Host(FontHostPlatform.None));

        string[] expected9 = ["Beta", "Alpha"];

        CollectionAssert.AreEqual(expected9, index.Entries.Select(static e => e.FamilyName).ToArray());
        string[] expected10 = ["memory font 0", "memory font 1"];
        CollectionAssert.AreEqual(expected10, index.Entries.Select(static e => e.Location).ToArray());
        Assert.IsTrue(index.Entries.All(static e => e.Origin == FontIndexOrigin.Memory));
    }

    // ------------------------------------------------------------------ coverage

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_IsComputedOnFirstUseAndKept()
    {
        string path = WriteFont("lazy/l.ttf", Font("Lazy"));
        string kept = WriteFont("lazy/k.ttf", Font("Kept"));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var index = FontIndex.Create(Sources(files: [path, kept]), reporter, Host(FontHostPlatform.None));
        FontIndexEntry lazy = index.Entries.Single(static e => e.FamilyName == "Lazy");
        FontIndexEntry other = index.Entries.Single(static e => e.FamilyName == "Kept");

        // Nothing was read at indexing time: a file that is gone by the first query has no coverage, and says so.
        File.Delete(path);
        CoverageIndex gone = lazy.Coverage;

        Assert.AreSame(CoverageIndex.Empty, gone);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        CoverageIndex first = other.Coverage;
        Assert.AreEqual(3, first.Count);
        File.Delete(kept);
        Assert.AreSame(first, other.Coverage, "The coverage is computed once.");
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_ComputedFromSeveralThreads_IsOneInstance()
    {
        string path = WriteFont("threads/t.ttf", Font("Threads"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        FontIndexEntry entry = Assert.ContainsSingle(FontIndex.Create(Sources(files: [path]), reporter, Host(FontHostPlatform.None)).Entries);
        var results = new CoverageIndex[16];

        Parallel.For(0, results.Length, i => results[i] = entry.Coverage);

        Assert.IsTrue(results.All(r => ReferenceEquals(r, results[0])));
        Assert.AreEqual(3, results[0].Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_Format4_UsesSegmentsAndGlyphArraysAndDropsNotdef()
    {
        byte[] cmap = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4(
        [
            new TableBytes.Segment(65, 67, -64),
            new TableBytes.Segment(0x410, 0x412, 0, [3, 0, 1]),
            new TableBytes.Segment(0x500, 0x503, -0x4FF),
            new TableBytes.Segment(0xFFFF, 0xFFFF, 1),
        ])));

        // The 0x500 segment maps 0x500..0x503 to glyphs 1..4, but the face has glyphs 0..3 only.
        AssertCoverage(cmap, 65, 66, 67, 0x410, 0x412, 0x500, 0x501, 0x502);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_Format12_ClipsGroupsToTheGlyphsThatExist()
    {
        byte[] cmap = TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12,
        [
            (0x41, 0x43, 1),
            (0x1F600, 0x1F60F, 2),
            (0x20000, 0x20005, 0),
            (0x30000, 0x30002, 5),
        ])));

        // Glyph = 2 + (code - 0x1F600): only glyphs 2 and 3 exist. Glyph = code - 0x20000: glyph 0 is .notdef, glyphs 4 and 5 are missing.
        AssertCoverage(cmap, 0x41, 0x42, 0x43, 0x1F600, 0x1F601, 0x20001, 0x20002, 0x20003);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_Format13_IsAllOrNothingPerGroupAndAddsToTheChosenSubtable()
    {
        byte[] cmap = TableBytes.Cmap(
            (3, 10, TableBytes.CmapFormat12(12, [(0x41, 0x42, 1)])),
            (0, 6, TableBytes.CmapFormat12(13, [(0x3000, 0x3004, 3), (0x4000, 0x4001, 9), (0x5000, 0x5000, 0)])));

        AssertCoverage(cmap, 0x41, 0x42, 0x3000, 0x3001, 0x3002, 0x3003, 0x3004);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_Formats0610And14_FollowTheirSubtables()
    {
        AssertCoverage(TableBytes.Cmap((3, 1, TableBytes.CmapFormat6(0x400, 1, 0, 2, 3))), 0x400, 0x402, 0x403);
        AssertCoverage(TableBytes.Cmap((3, 10, TableBytes.CmapFormat10(0x1F300, 1, 2, 0, 3))), 0x1F300, 0x1F301, 0x1F303);
        AssertCoverage(TableBytes.Cmap((0, 3, TableBytes.CmapFormat0(new Dictionary<int, int> { [65] = 1, [200] = 3, [250] = 9 }))), 65, 200);

        // A variation-sequence subtable maps no base character of its own.
        AssertCoverage(
            TableBytes.Cmap(
                (3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(65, 65, -64), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])),
                (0, 5, TableBytes.CmapFormat14([(0xFE00, [(0x4E00u, 3)], [(0x4E10u, 2)])]))),
            65);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    [Requirement("FR-LYT-011")]
    public void Coverage_SymbolFont_AlsoCoversTheCodesThatTheSymbolRuleMoves()
    {
        // 0xF041..0xF043 map to glyphs 1..3: (0xF041 + 4032) & 0xFFFF == 1.
        byte[] cmap = TableBytes.Cmap((3, 0, TableBytes.CmapFormat4([new TableBytes.Segment(0xF041, 0xF043, 4032), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));

        AssertCoverage(cmap, 0x41, 0x42, 0x43, 0xF041, 0xF042, 0xF043);
        FontIndexEntry entry = Assert.ContainsSingle(IndexOne(Font("Sym", cmap: cmap)).Entries);
        Assert.IsTrue(entry.IsSymbolFont);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_MacintoshOnlyFont_CoversTheCharactersOfTheMacRomanCodes()
    {
        // Mac OS Roman 0x41 is A, 0x8A is a with diaeresis (U+00E4), 0x80 is A with diaeresis (U+00C4).
        byte[] cmap = TableBytes.Cmap((1, 0, TableBytes.CmapFormat0(new Dictionary<int, int> { [0x41] = 1, [0x8A] = 2, [0x80] = 3 })));

        AssertCoverage(cmap, 0x41, 0xC4, 0xE4);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void Coverage_FontWithoutAnyMapping_IsEmpty()
    {
        byte[] cmap = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));

        FontIndexEntry entry = Assert.ContainsSingle(IndexOne(Font("Blank", cmap: cmap)).Entries);

        Assert.AreEqual(0, entry.Coverage.Count);
        Assert.AreEqual(0, entry.Coverage.RangeCount);
        Assert.IsFalse(entry.Coverage.Contains(65));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    [DataRow("Noto Sans")]
    [DataRow("Noto Sans Hebrew")]
    [DataRow("Noto Sans CJK SC")]
    [DataRow("Noto Color Emoji")]
    public void BundledFont_IndexedFromItsFile_HasTheFactsOfItsTablesAndTheCoverageOfItsMapping(string family)
    {
        TestFontFile font = TestFontFiles.Get(family);
        byte[] bytes = font.ReadAllBytes();
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var index = FontIndex.Create(Sources(files: [font.Path]), reporter, Host(FontHostPlatform.None));

        FontIndexEntry entry = Assert.ContainsSingle(index.Entries);
        Assert.AreEqual(family, entry.FamilyName);
        Assert.AreEqual(bytes.Length, entry.FileSize);
        Assert.AreEqual((DateTime?)File.GetLastWriteTimeUtc(font.Path), entry.LastWriteTimeUtc);
        Assert.AreEqual(font.Path, entry.Location);
        int os2 = TableOffset(bytes, "OS/2");
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(os2 + 4)), entry.Weight);
        Assert.AreEqual((FontFaceStretch)BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(os2 + 6)), entry.Stretch);
        Assert.AreEqual((FontEmbeddingPermissions)(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(os2 + 8)) & 0x030E), entry.EmbeddingPermissions);
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(TableOffset(bytes, "head") + 18)), entry.UnitsPerEm);
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(TableOffset(bytes, "maxp") + 4)), entry.GlyphCount);

        // The coverage is exactly the set of code points that the face maps, found here by asking the face about every code point.
        FontFace face = FontFace.Load(bytes)[0];
        CoverageIndex coverage = entry.Coverage;
        int mapped = 0;
        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            bool expected = face.TryGetGlyph(codePoint, out _);
            if (expected)
            {
                mapped++;
            }

            if (expected != coverage.Contains(codePoint))
            {
                Assert.Fail($"{family}: U+{codePoint:X4} is {(expected ? "mapped" : "not mapped")} by the face but {(expected ? "missing from" : "in")} the coverage.");
            }
        }

        Assert.AreEqual(mapped, coverage.Count);
        Assert.IsGreaterThan(0, mapped);
        Assert.IsLessThanOrEqualTo(mapped, coverage.RangeCount, "The coverage is stored as ranges, never as more entries than code points.");
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void BundledFonts_CoverTheirScriptsAndNotTheOthers()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var sources = new FontSources
        {
            Files = [TestFontFiles.Get("Noto Sans").Path, TestFontFiles.Get("Noto Sans Hebrew").Path, TestFontFiles.Get("Noto Sans Thai").Path],
            IncludeSystemFonts = false,
        };

        var index = FontIndex.Create(sources, reporter, Host(FontHostPlatform.None));
        CoverageIndex latin = index.Entries.Single(static e => e.FamilyName == "Noto Sans").Coverage;
        CoverageIndex hebrew = index.Entries.Single(static e => e.FamilyName == "Noto Sans Hebrew").Coverage;
        CoverageIndex thai = index.Entries.Single(static e => e.FamilyName == "Noto Sans Thai").Coverage;

        Assert.IsTrue(latin.ContainsAll("Hello"u8.ToArray().Select(static b => (int)b).ToArray()));
        Assert.IsTrue(latin.Contains(0x0416), "Cyrillic ZHE");
        Assert.IsFalse(latin.Contains(0x05D0), "HEBREW LETTER ALEF");
        Assert.IsTrue(hebrew.ContainsAll([0x05D0, 0x05D1, 0x05B0]));
        Assert.IsFalse(hebrew.Contains(0x0E01), "THAI CHARACTER KO KAI");
        Assert.IsTrue(thai.ContainsAll([0x0E01, 0x0E02, 0x0E31]));
        Assert.IsFalse(thai.ContainsAll([0x0E01, 0x05D0]), "All code points must be covered.");
    }

    // ------------------------------------------------------------------ the code point set

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void CodePointSetBuilder_MergesOverlappingAndAdjacentRangesInAnyOrder()
    {
        var builder = new CodePointSetBuilder();
        builder.Add(100, 110);
        builder.Add(5);
        builder.Add(111, 120);
        builder.Add(7, 9);
        builder.Add(6);
        builder.Add(105, 106);
        builder.Add(200);
        builder.Add(200);
        builder.Add(0x10FFFF);
        builder.Add(0x10FFFE);

        CoverageIndex index = builder.Build();

        Assert.AreEqual(4, index.RangeCount);
        Assert.AreEqual((5, 9), index.GetRange(0));
        Assert.AreEqual((100, 120), index.GetRange(1));
        Assert.AreEqual((200, 200), index.GetRange(2));
        Assert.AreEqual((0x10FFFE, 0x10FFFF), index.GetRange(3));
        Assert.AreEqual(5 + 21 + 1 + 2, index.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void CodePointSetBuilder_IgnoresValuesOutsideUnicodeAndEmptyRanges()
    {
        var builder = new CodePointSetBuilder();
        builder.Add(-5);
        builder.Add(0x110000);
        builder.Add(10, 9);
        builder.Add(-3, 2);
        builder.Add(0x10FFFE, 0x200000);

        CoverageIndex index = builder.Build();

        Assert.AreEqual(2, index.RangeCount);
        Assert.AreEqual((0, 2), index.GetRange(0));
        Assert.AreEqual((0x10FFFE, 0x10FFFF), index.GetRange(1));
        Assert.AreEqual(5, index.Count);
        Assert.IsFalse(index.Contains(-1));
        Assert.IsFalse(index.Contains(0x110000));
        Assert.IsTrue(index.Contains(0));
        Assert.IsTrue(index.Contains(0x10FFFF));
        Assert.AreSame(CoverageIndex.Empty, new CodePointSetBuilder().Build());
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void CoverageIndex_Contains_IsExactAtEveryRangeBoundary()
    {
        var builder = new CodePointSetBuilder();
        builder.Add(10, 12);
        builder.Add(20, 20);
        builder.Add(30, 35);
        CoverageIndex index = builder.Build();
        HashSet<int> expected = [10, 11, 12, 20, 30, 31, 32, 33, 34, 35];

        for (int codePoint = 0; codePoint < 50; codePoint++)
        {
            Assert.AreEqual(expected.Contains(codePoint), index.Contains(codePoint), "U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.IsTrue(index.ContainsAll([]));
        Assert.IsTrue(index.ContainsAll([10, 20, 35]));
        Assert.IsFalse(index.ContainsAll([10, 20, 36]));
        Assert.IsFalse(CoverageIndex.Empty.Contains(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => index.GetRange(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => index.GetRange(-1));
    }

    // ------------------------------------------------------------------ helpers

    private static FontSources Sources(IReadOnlyList<string>? folders = null, IReadOnlyList<string>? files = null)
    {
        return new FontSources { Folders = folders ?? [], Files = files ?? [], IncludeSystemFonts = false };
    }

    private static SystemFontEnvironment Host(FontHostPlatform platform, string fonts = "")
    {
        return new SystemFontEnvironment(
            platform,
            static _ => null,
            folder => folder == Environment.SpecialFolder.Fonts ? fonts : string.Empty);
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Location?.PartName + " " + string.Join(",", d.Arguments.Select(static a => a.Value))));
    }

    private static int[] CodePoints(CoverageIndex index)
    {
        var codePoints = new List<int>();
        for (int i = 0; i < index.RangeCount; i++)
        {
            (int first, int last) = index.GetRange(i);
            codePoints.AddRange(Enumerable.Range(first, last - first + 1));
        }

        return [.. codePoints];
    }

    private static FontIndex IndexOne(byte[] font)
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);
        Assert.AreEqual(1, builder.AddMemoryFont(font, "one"));
        return builder.Build();
    }

    private static void AssertCoverage(byte[] cmap, params int[] expected)
    {
        FontIndexEntry entry = Assert.ContainsSingle(IndexOne(Font("Coverage", cmap: cmap)).Entries);

        CoverageIndex coverage = entry.Coverage;

        CollectionAssert.AreEqual(expected.Order().ToArray(), CodePoints(coverage));
        Assert.AreEqual(expected.Length, coverage.Count);
        foreach (int codePoint in expected)
        {
            Assert.IsTrue(coverage.Contains(codePoint), "U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }

        // The same set that the public lookup of the face gives.
        FontFace face = entry.OpenFace()!;
        HashSet<int> mapped = [.. expected];
        foreach (int codePoint in expected.Concat([0, 0x40, 0x44, 0x100, 0x1F5FF, 0x1F610, 0x20000, 0x30000, 0x10FFFF]))
        {
            Assert.AreEqual(mapped.Contains(codePoint), face.TryGetGlyph(codePoint, out _), "U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private string WriteFont(string relativePath, byte[] font)
    {
        return WriteFile(relativePath, font);
    }

    private string WriteFile(string relativePath, byte[] data)
    {
        string path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static List<(string Tag, byte[] Data)> CollectionFace(string family)
    {
        return Tables(family, "Regular", TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(65, 67, -64), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)]))), 400, 0x40, 0, 5, null);
    }

    private static byte[] Font(
        string family,
        string subfamily = "Regular",
        byte[]? cmap = null,
        int weight = 400,
        ushort selection = 0x40,
        ushort macStyle = 0,
        int width = 5,
        IReadOnlyList<(int Platform, int Encoding, int Language, int NameId, string Value)>? names = null)
    {
        cmap ??= TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(65, 67, -64), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));
        return SfntTestFonts.Font(SfntTestFonts.TrueType, Tables(family, subfamily, cmap, weight, selection, macStyle, width, names));
    }

    private static List<(string Tag, byte[] Data)> Tables(
        string family,
        string subfamily,
        byte[] cmap,
        int weight,
        ushort selection,
        ushort macStyle,
        int width,
        IReadOnlyList<(int Platform, int Encoding, int Language, int NameId, string Value)>? extraNames)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. s_contours.Select(static c => c.Length == 0 ? [] : GlyfTestData.Simple(GlyfTestData.On(c)))]);
        FontTableWriter hmtx = new();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance).S16(0);
        }

        List<(int Platform, int Encoding, int Language, int NameId, string Value)> names =
        [
            (3, 1, 0x409, 1, family),
            (3, 1, 0x409, 2, subfamily),
            (3, 1, 0x409, 4, family + " " + subfamily),
            (3, 1, 0x409, 6, family.Replace(" ", string.Empty, StringComparison.Ordinal) + "-" + subfamily.Replace(" ", string.Empty, StringComparison.Ordinal)),
            .. extraNames ?? [],
        ];
        return
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: macStyle, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
            ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
            ("maxp", TableBytes.Maxp10(4)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", cmap),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4, weight: weight, width: width, selection: selection)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", NameTable(names)),
        ];
    }

    private static byte[] NameTable(List<(int Platform, int Encoding, int Language, int NameId, string Value)> records)
    {
        var values = new List<byte[]>();
        foreach ((int platform, _, _, _, string value) in records)
        {
            values.Add(platform == 1 ? Encoding.Latin1.GetBytes(value) : Encoding.BigEndianUnicode.GetBytes(value));
        }

        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Count).U16(6 + (12 * records.Count));
        int offset = 0;
        for (int i = 0; i < records.Count; i++)
        {
            (int platform, int encoding, int language, int nameId, _) = records[i];
            writer.U16(platform).U16(encoding).U16(language).U16(nameId).U16(values[i].Length).U16(offset);
            offset += values[i].Length;
        }

        foreach (byte[] value in values)
        {
            writer.Bytes(value);
        }

        return writer.ToArray();
    }

    /// <summary>Finds the offset of a table of a single sfnt font by reading its directory, independently of the code under test.</summary>
    private static int TableOffset(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        throw new InvalidOperationException("No table " + tag);
    }
}
