// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The font provider (T12.02.04, FR-LYT-047 to FR-LYT-049, FR-LYT-051): creation from options, family lookup, the version, the overlay
/// of document fonts and its precedence both ways, deduplication by content across the layers, fallback by coverage, thread safety and
/// identical resolution on different hosts. The fonts are small ones that the tests build byte by byte, with cmaps whose code points the
/// test states itself; nothing reads the fonts of the machine except the one test of the default provider.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontProviderTests
{
    private const ushort Regular = 0x40;
    private const ushort Bold = 0x20;
    private const ushort Italic = 0x01;
    private const ushort BoldItalic = 0x21;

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
        _root = Path.Combine(Path.GetTempPath(), "ps-fontprovider-" + Guid.NewGuid().ToString("N"));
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

    // ------------------------------------------------------------------ creation, families and the lookup

    [TestMethod]
    [Requirement("FR-LYT-047")]
    [Requirement("FR-LYT-040")]
    public void Create_IndexesFoldersFilesAndMemoryFonts_AndListsTheirFamiliesInOrdinalOrder()
    {
        string folder = Path.Combine(_root, "folder");
        WriteFont("folder/sub/zeta-bold.ttf", Font("Zeta", "Bold", weight: 700, selection: Bold, macStyle: 1));
        WriteFont("folder/zeta.ttf", Font("Zeta"));
        string file = WriteFont("loose/omega.ttf", Font("Omega"));
        WriteFont("loose/ignored.ttf", Font("Not Listed"));
        byte[] memory = Font("alpha");
        var options = new FontOptions { Sources = new FontSources { Folders = [folder], Files = [file], MemoryFonts = [memory], IncludeSystemFonts = false } };
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        using var provider = FontProvider.CreateCore(options, reporter, isShared: false, Host(FontHostPlatform.None));

        IReadOnlyList<FontFamilyInfo> families = provider.GetFamilies();
        string[] expectedNames = ["Omega", "Zeta", "alpha"];
        CollectionAssert.AreEqual(expectedNames, families.Select(static f => f.Name).ToArray(), "Ordinal order puts lower case last.");
        Assert.AreEqual(1, families[0].FaceCount);
        Assert.AreEqual(2, families[1].FaceCount);
        string[] expectedSubfamilies = ["Bold", "Regular"];
        CollectionAssert.AreEqual(expectedSubfamilies, families[1].SubfamilyNames.ToArray());
        Assert.AreSame(families, provider.GetFamilies(), "The list is built once.");
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Create_ReportsUnusableFontsToTheGivenSink()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new FontOptions { Sources = new FontSources { MemoryFonts = [new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, Font("Fine")], IncludeSystemFonts = false } };

        using var provider = FontProvider.Create(options, sink);

        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        Assert.AreEqual("Fine", Assert.ContainsSingle(provider.GetFamilies()).Name);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Create_CopiesTheOptionsItWasGiven()
    {
        var options = new FontOptions { Sources = new FontSources { MemoryFonts = [Font("One")], IncludeSystemFonts = false }, DefaultRegularFont = "Fixture Sans" };

        using var provider = FontProvider.Create(options);

        Assert.AreSame(options, provider.Options);
        Assert.AreEqual("Fixture Sans", provider.Options.DefaultRegularFont);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Resolve_FindsTheFamilyWhateverItsCase_AndAnswersForTheRequest()
    {
        using FontProvider provider = ProviderOf(Font("Fixture Sans"));
        var request = new FontRequest("fIXTURE sANS", Language: "de");

        FontResolution resolution = provider.Resolve(request);

        Assert.IsTrue(resolution.IsResolved);
        Assert.AreEqual("Fixture Sans", resolution.Face!.FamilyName);
        Assert.AreEqual(request, resolution.Request);
        Assert.IsFalse(resolution.SyntheticBold);
        Assert.IsFalse(resolution.SyntheticItalic);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Resolve_UnknownFamily_ReturnsNoFace()
    {
        using FontProvider provider = ProviderOf(Font("Fixture Sans"));

        FontResolution resolution = provider.Resolve(new FontRequest("Calibri"));

        Assert.IsFalse(resolution.IsResolved);
        Assert.IsNull(resolution.Face);
        Assert.AreEqual("Calibri", resolution.Request.Family);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    [DataRow("")]
    [DataRow("   ")]
    public void Resolve_RequestWithoutAFamily_Throws(string family)
    {
        using FontProvider provider = ProviderOf(Font("Fixture Sans"));

        Assert.ThrowsExactly<ArgumentException>(() => provider.Resolve(new FontRequest(family)));
        Assert.ThrowsExactly<ArgumentException>(() => provider.Resolve(default));
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Resolve_PicksTheFaceWhoseBoldAndItalicFlagsDifferLeast_AndAsksForSynthesisOnlyWhenTheFaceLacksTheStyle()
    {
        using FontProvider full = ProviderOf(
            Font("Family", "Italic", selection: Italic, macStyle: 2),
            Font("Family", "Regular"),
            Font("Family", "Bold Italic", weight: 700, selection: BoldItalic, macStyle: 3),
            Font("Family", "Bold", weight: 700, selection: Bold, macStyle: 1));
        using FontProvider regularAndBold = ProviderOf(Font("Family", "Bold", weight: 700, selection: Bold, macStyle: 1), Font("Family"));
        using FontProvider onlyRegular = ProviderOf(Font("Family"));
        using FontProvider onlyItalic = ProviderOf(Font("Family", "Italic", selection: Italic, macStyle: 2));

        AssertFace(full, bold: false, italic: false, "Regular", synthBold: false, synthItalic: false);
        AssertFace(full, bold: true, italic: false, "Bold", synthBold: false, synthItalic: false);
        AssertFace(full, bold: false, italic: true, "Italic", synthBold: false, synthItalic: false);
        AssertFace(full, bold: true, italic: true, "Bold Italic", synthBold: false, synthItalic: false);
        AssertFace(regularAndBold, bold: true, italic: true, "Bold", synthBold: false, synthItalic: true);
        AssertFace(regularAndBold, bold: false, italic: true, "Regular", synthBold: false, synthItalic: true);
        AssertFace(onlyRegular, bold: true, italic: true, "Regular", synthBold: true, synthItalic: true);
        AssertFace(onlyItalic, bold: false, italic: false, "Italic", synthBold: false, synthItalic: false);
        AssertFace(onlyItalic, bold: true, italic: false, "Italic", synthBold: true, synthItalic: false);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Resolve_EqualFacesStayInTheOrderOfTheIndex_MemoryFontsBeforeFilesBeforeSystemFonts()
    {
        string callerFile = WriteFont("caller/a.ttf", Font("Same", cmap: Cmap(65, 67)));
        string systemFile = WriteFont("system/a.ttf", Font("Same", cmap: Cmap(68, 70)));
        byte[] memory = Font("Same", cmap: Cmap(0x400, 0x402));
        var sources = new FontSources { Files = [callerFile], MemoryFonts = [memory], IncludeSystemFonts = true };
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = sources },
            reporter,
            isShared: false,
            Host(FontHostPlatform.Windows, Path.Combine(_root, "system")));

        Assert.AreEqual(3, provider.Index.Count);
        CollectionAssert.AreEqual(
            new[] { FontIndexOrigin.Memory, FontIndexOrigin.CallerFile, FontIndexOrigin.System },
            provider.Index.Entries.Select(static e => e.Origin).ToArray());
        Assert.IsTrue(provider.Resolve(new FontRequest("Same")).Face!.TryGetGlyph(0x400, out _), "The memory font comes first.");
        Assert.AreEqual(systemFile, provider.Index.Entries[2].Location);
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Resolve_FaceThatVanishedAfterIndexing_FallsBackToTheNextFaceOfTheFamily()
    {
        string gone = WriteFont("files/a-regular.ttf", Font("Moving"));
        string bold = WriteFont("files/b-bold.ttf", Font("Moving", "Bold", weight: 700, selection: Bold, macStyle: 1));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = new FontSources { Files = [gone, bold], IncludeSystemFonts = false } },
            reporter,
            isShared: false,
            Host(FontHostPlatform.None));
        File.Delete(gone);

        FontResolution resolution = provider.Resolve(new FontRequest("Moving"));

        Assert.AreEqual("Bold", resolution.Face!.SubfamilyName);
        Assert.IsTrue(resolution.SyntheticItalic is false && resolution.SyntheticBold is false);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-048")]
    public void Resolve_KeepsTheOpenedFace_UntilTheCachesAreCleared()
    {
        string path = WriteFont("cache/c.ttf", Font("Cached"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = new FontSources { Files = [path], IncludeSystemFonts = false } },
            reporter,
            isShared: false,
            Host(FontHostPlatform.None));

        FontFace first = provider.Resolve(new FontRequest("Cached")).Face!;
        FontFace again = provider.Resolve(new FontRequest("CACHED")).Face!;
        long version = provider.Version;
        provider.ClearCaches();
        FontFace afterClear = provider.Resolve(new FontRequest("Cached")).Face!;

        Assert.AreSame(first, again);
        Assert.AreNotSame(first, afterClear);
        Assert.AreEqual(first.Id, afterClear.Id, "The same font file is the same face.");
        Assert.AreEqual(version, provider.Version, "Clearing caches changes memory, not what the provider resolves.");
    }

    [TestMethod]
    [Requirement("FR-LYT-048")]
    public void Resolve_FromManyThreads_ReturnsOneFacePerEntry()
    {
        string path = WriteFont("threads/t.ttf", Font("Threaded"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = new FontSources { Files = [path], MemoryFonts = [Font("Other")], IncludeSystemFonts = false } },
            reporter,
            isShared: false,
            Host(FontHostPlatform.None));
        var faces = new FontFace?[64];
        var families = new IReadOnlyList<FontFamilyInfo>[faces.Length];

        Parallel.For(0, faces.Length, i =>
        {
            faces[i] = provider.Resolve(new FontRequest("Threaded")).Face;
            families[i] = provider.GetFamilies();
            _ = provider.FindFallback(new FallbackRequest("A"));
        });

        Assert.IsNotNull(faces[0]);
        Assert.IsTrue(faces.All(f => ReferenceEquals(f, faces[0])));
        Assert.IsTrue(families.All(f => ReferenceEquals(f, families[0])));
    }

    // ------------------------------------------------------------------ the version

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Version_IsDifferentForEveryProvider_AndForEveryOverlay_AndDoesNotChangeForAProvider()
    {
        using FontProvider a = ProviderOf(Font("One"));
        using FontProvider b = ProviderOf(Font("One"));
        FontFace embedded = Face(Font("Embedded"));
        long before = a.Version;

        using FontProvider overlay1 = a.WithDocumentFonts([embedded]);
        using FontProvider overlay2 = a.WithDocumentFonts([embedded]);

        Assert.AreNotEqual(a.Version, b.Version, "Two providers with the same sources are still two providers.");
        Assert.AreEqual(4, new[] { a.Version, b.Version, overlay1.Version, overlay2.Version }.Distinct().Count());
        Assert.AreEqual(before, a.Version, "Making an overlay does not change the base.");
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void Version_ThroughTheInterface_IsTheVersionOfTheProvider()
    {
        using FontProvider provider = ProviderOf(Font("One"));
        IFontProvider asInterface = provider;

        Assert.AreEqual(provider.Version, asInterface.Version);
        Assert.AreEqual("One", Assert.ContainsSingle(asInterface.GetFamilies()).Name);
        Assert.IsTrue(asInterface.Resolve(new FontRequest("One")).IsResolved);
    }

    // ------------------------------------------------------------------ the overlay of document fonts

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_DocumentFontWinsForAnEqualFamily_ByDefault()
    {
        using FontProvider provider = ProviderOf(Font("Shared", cmap: Cmap(65, 67)), Font("Installed Only", cmap: Cmap(65, 67)));
        FontFace embedded = Face(Font("Shared", cmap: Cmap(68, 70)));
        FontFace embeddedOnly = Face(Font("Embedded Only", cmap: Cmap(68, 70)));

        using FontProvider overlay = provider.WithDocumentFonts([embedded, embeddedOnly]);

        Assert.IsTrue(overlay.Resolve(new FontRequest("Shared")).Face!.TryGetGlyph('D', out _), "The embedded Shared wins.");
        Assert.IsFalse(overlay.Resolve(new FontRequest("Shared")).Face!.TryGetGlyph('A', out _));
        Assert.AreSame(embeddedOnly, overlay.Resolve(new FontRequest("Embedded Only")).Face);
        Assert.IsTrue(overlay.Resolve(new FontRequest("Installed Only")).IsResolved);
        string[] expectedFamilies = ["Embedded Only", "Installed Only", "Shared"];
        CollectionAssert.AreEqual(expectedFamilies, overlay.GetFamilies().Select(static f => f.Name).ToArray());
        Assert.AreEqual(2, overlay.GetFamilies().Single(static f => f.Name == "Shared").FaceCount, "Both faces stay: the order only decides who is used first.");
        CollectionAssert.AreEqual(
            new[] { FontIndexOrigin.Document, FontIndexOrigin.Document, FontIndexOrigin.Memory, FontIndexOrigin.Memory },
            overlay.Index.Entries.Select(static e => e.Origin).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_InstalledFontWinsForAnEqualFamily_WithPreferInstalledOverDocument()
    {
        FontOptions options = new()
        {
            Sources = new FontSources
            {
                MemoryFonts = [Font("Shared", cmap: Cmap(65, 67)), Font("Installed Only", cmap: Cmap(65, 67))],
                IncludeSystemFonts = false,
                PreferInstalledOverDocument = true,
            },
        };
        using var provider = FontProvider.Create(options);
        FontFace embedded = Face(Font("Shared", cmap: Cmap(68, 70)));
        FontFace embeddedOnly = Face(Font("Embedded Only", cmap: Cmap(68, 70)));

        using FontProvider overlay = provider.WithDocumentFonts([embedded, embeddedOnly]);

        Assert.IsTrue(overlay.Resolve(new FontRequest("Shared")).Face!.TryGetGlyph('A', out _), "The installed Shared wins.");
        Assert.IsFalse(overlay.Resolve(new FontRequest("Shared")).Face!.TryGetGlyph('D', out _));
        Assert.AreSame(embeddedOnly, overlay.Resolve(new FontRequest("Embedded Only")).Face, "A family that is not installed still comes from the document.");
        CollectionAssert.AreEqual(
            new[] { FontIndexOrigin.Memory, FontIndexOrigin.Memory, FontIndexOrigin.Document, FontIndexOrigin.Document },
            overlay.Index.Entries.Select(static e => e.Origin).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_DoesNotChangeTheBaseProvider()
    {
        using FontProvider provider = ProviderOf(Font("Shared", cmap: Cmap(65, 67)));
        long version = provider.Version;
        string[] families = provider.GetFamilies().Select(static f => f.Name).ToArray();
        int count = provider.Index.Count;

        using FontProvider overlay = provider.WithDocumentFonts([Face(Font("Shared", cmap: Cmap(68, 70))), Face(Font("Extra"))]);

        Assert.AreNotSame(provider, overlay);
        Assert.AreEqual(version, provider.Version);
        Assert.AreEqual(count, provider.Index.Count);
        CollectionAssert.AreEqual(families, provider.GetFamilies().Select(static f => f.Name).ToArray());
        Assert.IsTrue(provider.Resolve(new FontRequest("Shared")).Face!.TryGetGlyph('A', out _));
        Assert.IsFalse(provider.Resolve(new FontRequest("Extra")).IsResolved);
        Assert.IsTrue(overlay.Resolve(new FontRequest("Extra")).IsResolved);
        Assert.AreNotEqual(provider.Version, overlay.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_TwoPresentationsOnOneProvider_DoNotSeeEachOther()
    {
        using FontProvider provider = ProviderOf(Font("Installed"));

        using FontProvider first = provider.WithDocumentFonts([Face(Font("First Deck"))]);
        using FontProvider second = provider.WithDocumentFonts([Face(Font("Second Deck"))]);

        Assert.IsTrue(first.Resolve(new FontRequest("First Deck")).IsResolved);
        Assert.IsFalse(first.Resolve(new FontRequest("Second Deck")).IsResolved);
        Assert.IsTrue(second.Resolve(new FontRequest("Second Deck")).IsResolved);
        Assert.IsFalse(second.Resolve(new FontRequest("First Deck")).IsResolved);
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_OnAnOverlay_ReplacesTheDocumentFontsOfThatOverlay()
    {
        using FontProvider provider = ProviderOf(Font("Installed"));
        using FontProvider first = provider.WithDocumentFonts([Face(Font("First Deck"))]);

        using FontProvider second = first.WithDocumentFonts([Face(Font("Second Deck"))]);

        Assert.IsFalse(second.Resolve(new FontRequest("First Deck")).IsResolved);
        Assert.IsTrue(second.Resolve(new FontRequest("Second Deck")).IsResolved);
        Assert.IsTrue(second.Resolve(new FontRequest("Installed")).IsResolved);
        Assert.AreSame(provider, first.WithDocumentFonts([]), "Without document fonts the result is the provider that Create made.");
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_NoFacesOrDocumentFontsSwitchedOff_ReturnsTheBaseProvider()
    {
        using FontProvider provider = ProviderOf(Font("Installed"));
        FontOptions off = new() { Sources = new FontSources { MemoryFonts = [Font("Installed")], IncludeSystemFonts = false, IncludeDocumentFonts = false } };
        using var ignoring = FontProvider.Create(off);

        Assert.AreSame(provider, provider.WithDocumentFonts([]));
        Assert.AreSame(ignoring, ignoring.WithDocumentFonts([Face(Font("Embedded"))]));
        Assert.IsFalse(ignoring.Resolve(new FontRequest("Embedded")).IsResolved);
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_NullListOrNullFace_Throws()
    {
        using FontProvider provider = ProviderOf(Font("Installed"));

        Assert.ThrowsExactly<ArgumentNullException>(() => provider.WithDocumentFonts(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.WithDocumentFonts([null!]));
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    [Requirement("FR-LYT-046")]
    public void WithDocumentFonts_FaceWithTheSameDataAsAMemoryFont_IsListedOnce_InBothPrecedenceModes()
    {
        byte[] data = Font("Twin", cmap: Cmap(65, 67));
        byte[] other = Font("Twin", cmap: Cmap(68, 70));
        foreach (bool preferInstalled in new[] { false, true })
        {
            var options = new FontOptions { Sources = new FontSources { MemoryFonts = [data], IncludeSystemFonts = false, PreferInstalledOverDocument = preferInstalled } };
            using var provider = FontProvider.Create(options);

            using FontProvider overlay = provider.WithDocumentFonts([Face(data.ToArray()), Face(other)]);

            Assert.AreEqual(2, overlay.Index.Count, "The copy of the memory font is dropped, the different font of the same family stays.");
            Assert.AreEqual(2, Assert.ContainsSingle(overlay.GetFamilies()).FaceCount);
            FontIndexOrigin[] origins = [.. overlay.Index.Entries.Select(static e => e.Origin)];
            CollectionAssert.AreEqual(
                preferInstalled ? new[] { FontIndexOrigin.Memory, FontIndexOrigin.Document } : new[] { FontIndexOrigin.Document, FontIndexOrigin.Document },
                origins,
                "The entry that comes first in the effective order is the one that stays (prefer installed: " + preferInstalled + ").");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    [Requirement("FR-LYT-046")]
    public void WithDocumentFonts_FaceWithTheSameDataAsAFileOfTheCaller_IsListedOnce_AndADifferentFileOfTheSameSizeIsNot()
    {
        byte[] data = Font("File Twin", cmap: Cmap(65, 67));
        byte[] sameSizeOtherContent = Font("File Twin", cmap: Cmap(68, 70));
        Assert.AreEqual(data.Length, sameSizeOtherContent.Length, "The fixture relies on two fonts of one size.");
        string twin = WriteFont("twin/a.ttf", data);
        string different = WriteFont("twin/b.ttf", sameSizeOtherContent);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = new FontSources { Files = [twin, different], IncludeSystemFonts = false } },
            reporter,
            isShared: false,
            Host(FontHostPlatform.None));

        using FontProvider overlay = provider.WithDocumentFonts([Face(data.ToArray())]);

        Assert.AreEqual(2, overlay.Index.Count);
        FontIndexEntry file = overlay.Index.Entries.Single(static e => e.Origin == FontIndexOrigin.CallerFile);
        Assert.AreEqual(different, file.Location, "The file with other content stays; the one that is the embedded font is dropped.");
        Assert.AreEqual(1, overlay.Index.Entries.Count(static e => e.Origin == FontIndexOrigin.Document));
        Assert.AreEqual(2, provider.Index.Count, "The base index still has both files.");
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void WithDocumentFonts_ListsTheSameFaceOnlyOnce_WhenTheDocumentEmbedsItTwice()
    {
        using FontProvider provider = ProviderOf(Font("Installed"));
        byte[] data = Font("Embedded Twice");

        using FontProvider overlay = provider.WithDocumentFonts([Face(data), Face(data.ToArray())]);

        Assert.AreEqual(2, overlay.Index.Count);
    }

    // ------------------------------------------------------------------ equal resolution on every host (FR-LYT-051)

    [TestMethod]
    [Requirement("FR-LYT-051")]
    public void Resolution_WithoutSystemFonts_IsTheSameOnEveryHost_AndTouchesNoSystemFolder()
    {
        string systemFolder = Path.Combine(_root, "system");
        WriteFont("system/segoe.ttf", Font("Host Font"));
        string file = WriteFont("explicit/e.ttf", Font("Explicit", cmap: Cmap(65, 67)));
        byte[] memory = Font("Memory", cmap: Cmap(68, 70));
        var options = new FontOptions { Sources = new FontSources { Files = [file], MemoryFonts = [memory], IncludeSystemFonts = false } };
        var results = new List<(string Families, string Ids, bool Host, int Diagnostics)>();

        foreach (SystemFontEnvironment host in new[] { Host(FontHostPlatform.Windows, systemFolder), Host(FontHostPlatform.Unix), Host(FontHostPlatform.MacOS), Host(FontHostPlatform.None) })
        {
            (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
            using var provider = FontProvider.CreateCore(options, reporter, isShared: false, host);
            string families = string.Join("|", provider.GetFamilies().Select(static f => f.Name + ":" + f.FaceCount));
            string[] names = ["Explicit", "Memory"];
            string ids = string.Join("|", names.Select(name => Convert.ToHexString(provider.Resolve(new FontRequest(name)).Face!.Id.ContentHash) + "#" + name));
            results.Add((families, ids, provider.Resolve(new FontRequest("Host Font")).IsResolved, sink.Diagnostics.Count));
        }

        Assert.AreEqual(4, results.Count);
        Assert.IsTrue(results.All(r => r == results[0]), "The providers of four hosts resolve differently.");
        Assert.AreEqual("Explicit:1|Memory:1", results[0].Families);
        Assert.IsFalse(results[0].Host);
        Assert.AreEqual(0, results[0].Diagnostics, "No PS1216 without system fonts: nothing was asked of the host.");
    }

    [TestMethod]
    [Requirement("FR-LYT-051")]
    [Requirement("FR-LYT-050")]
    public void SystemFonts_AreIndexedFromTheHostFolders_AndAHostWithoutThemReportsPs1216OncePerProvider()
    {
        string systemFolder = Path.Combine(_root, "system");
        WriteFont("system/segoe.ttf", Font("Host Font"));
        var options = new FontOptions { Sources = new FontSources { MemoryFonts = [Font("Memory")] } };
        (DiagnosticsReporter windowsReporter, CollectingDiagnosticsSink windowsSink) = SfntTestFonts.NewReporter();
        (DiagnosticsReporter noneReporter, CollectingDiagnosticsSink noneSink) = SfntTestFonts.NewReporter();

        using var windows = FontProvider.CreateCore(options, windowsReporter, isShared: false, Host(FontHostPlatform.Windows, systemFolder));
        using var none = FontProvider.CreateCore(options, noneReporter, isShared: false, Host(FontHostPlatform.None));
        using FontProvider overlay = none.WithDocumentFonts([Face(Font("Embedded"))]);
        _ = overlay.Resolve(new FontRequest("Memory"));
        _ = none.Resolve(new FontRequest("Host Font"));

        Assert.IsTrue(windows.Resolve(new FontRequest("Host Font")).IsResolved);
        Assert.IsFalse(none.Resolve(new FontRequest("Host Font")).IsResolved);
        Assert.IsTrue(overlay.Resolve(new FontRequest("Memory")).IsResolved);
        Assert.AreEqual(0, SfntTestFonts.Of(windowsSink, "PS1216").Count);
        Assert.AreEqual(1, SfntTestFonts.Of(noneSink, "PS1216").Count, Describe(noneSink));
    }

    // ------------------------------------------------------------------ fallback by coverage

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void FindFallback_ReturnsTheFirstFamilyInOrdinalOrderThatCoversTheWholeCluster()
    {
        using FontProvider provider = ProviderOf(
            Font("Zulu", cmap: Cmap(65, 70)),
            Font("Beta", cmap: Cmap(68, 70)),
            Font("Alpha", cmap: Cmap(65, 67)));

        Assert.AreEqual("Alpha", provider.FindFallback(new FallbackRequest("B"))!.FamilyName);
        Assert.AreEqual("Beta", provider.FindFallback(new FallbackRequest("E"))!.FamilyName);
        Assert.AreEqual("Zulu", provider.FindFallback(new FallbackRequest("AD"))!.FamilyName, "No other family maps both A and D.");
        Assert.IsNull(provider.FindFallback(new FallbackRequest("AG")), "No face maps G.");
        Assert.IsNull(provider.FindFallback(new FallbackRequest("一")));
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void FindFallback_PrefersTheFaceWhoseStyleMatches_InsideTheFamily()
    {
        using FontProvider provider = ProviderOf(
            Font("Alpha"),
            Font("Alpha", "Bold", weight: 700, selection: Bold, macStyle: 1),
            Font("Alpha", "Italic", selection: Italic, macStyle: 2));

        Assert.AreEqual("Regular", provider.FindFallback(new FallbackRequest("A"))!.SubfamilyName);
        Assert.AreEqual("Bold", provider.FindFallback(new FallbackRequest("A", Bold: true))!.SubfamilyName);
        Assert.AreEqual("Italic", provider.FindFallback(new FallbackRequest("A", Italic: true))!.SubfamilyName);
        Assert.AreEqual("Bold", provider.FindFallback(new FallbackRequest("A", Bold: true, Italic: true))!.SubfamilyName, "The first of the faces that differ by one flag.");
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void FindFallback_JoinersVariationSelectorsAndTagsNeedNoGlyph()
    {
        using FontProvider provider = ProviderOf(Font("Alpha", cmap: Cmap(65, 67)));

        Assert.AreEqual("Alpha", provider.FindFallback(new FallbackRequest("A‍️\U000E0061\U000E0100"))!.FamilyName);
        Assert.IsNull(provider.FindFallback(new FallbackRequest("‍️")), "A cluster of nothing but such characters asks for no face.");
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void FindFallback_SymbolFontServesOnlyTheSymbolRange()
    {
        byte[] symbolCmap = TableBytes.Cmap((3, 0, TableBytes.CmapFormat4([new TableBytes.Segment(0xF041, 0xF043, 4032), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));
        using FontProvider provider = ProviderOf(Font("Aaa Symbols", cmap: symbolCmap), Font("Latin", cmap: Cmap(65, 67)));

        Assert.AreEqual("Latin", provider.FindFallback(new FallbackRequest("A"))!.FamilyName, "A symbol font also maps the letters, but is not a letter font.");
        Assert.AreEqual("Aaa Symbols", provider.FindFallback(new FallbackRequest(""))!.FamilyName);
        Assert.IsNull(provider.FindFallback(new FallbackRequest("")));
    }

    [TestMethod]
    [Requirement("FR-LYT-047")]
    public void FindFallback_ClusterWithALoneSurrogate_NeedsTheReplacementCharacter()
    {
        using FontProvider provider = ProviderOf(Font("Alpha", cmap: Cmap(65, 67)));

        Assert.IsNull(provider.FindFallback(new FallbackRequest("\uD800")));
        Assert.ThrowsExactly<ArgumentException>(() => provider.FindFallback(new FallbackRequest(string.Empty)));
        Assert.ThrowsExactly<ArgumentException>(() => provider.FindFallback(default));
    }

    [TestMethod]
    [Requirement("FR-LYT-049")]
    public void FindFallback_SeesTheFacesOfTheDocument()
    {
        using FontProvider provider = ProviderOf(Font("Installed", cmap: Cmap(65, 67)));
        using FontProvider overlay = provider.WithDocumentFonts([Face(Font("Embedded", cmap: Cmap(68, 70)))]);

        Assert.IsNull(provider.FindFallback(new FallbackRequest("D")));
        Assert.AreEqual("Embedded", overlay.FindFallback(new FallbackRequest("D"))!.FamilyName);
    }

    // ------------------------------------------------------------------ disposal

    [TestMethod]
    [Requirement("FR-LYT-048")]
    public void Dispose_EndsTheProvider_AndDisposingAnOverlayDoesNotEndTheBase()
    {
        FontProvider provider = ProviderOf(Font("Installed"));
        FontProvider overlay = provider.WithDocumentFonts([Face(Font("Embedded"))]);

        overlay.Dispose();
        overlay.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => overlay.Resolve(new FontRequest("Embedded")));
        Assert.IsTrue(provider.Resolve(new FontRequest("Installed")).IsResolved);

        FontProvider second = provider.WithDocumentFonts([Face(Font("Embedded"))]);
        provider.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.Resolve(new FontRequest("Installed")));
        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.GetFamilies());
        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.FindFallback(new FallbackRequest("A")));
        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.WithDocumentFonts([Face(Font("Another"))]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => second.Resolve(new FontRequest("Embedded")), "An overlay lives on its base.");
        second.Dispose();
    }

    // ------------------------------------------------------------------ the default provider

    [TestMethod]
    [Requirement("FR-LYT-048")]
    public void DefaultProvider_IsCreatedOnceForAllThreads_AndIgnoresDisposal()
    {
        var providers = new FontProvider[8];

        Parallel.For(0, providers.Length, i => providers[i] = PowerSharpTextDefaults.FontProvider);

        Assert.IsNotNull(providers[0]);
        Assert.IsTrue(providers.All(p => ReferenceEquals(p, providers[0])));
        providers[0].Dispose();
        Assert.IsNotNull(providers[0].GetFamilies());
        Assert.AreSame(providers[0], PowerSharpTextDefaults.FontProvider);
        Assert.IsTrue(providers[0].Options.Sources.IncludeSystemFonts);
        Assert.AreSame(FontOptions.Default, providers[0].Options);
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultSystemFolders_AreTheFoldersOfTheHost()
    {
        IReadOnlyList<string> folders = FontProvider.GetDefaultSystemFolders();

        Assert.IsNotNull(folders);
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), folders);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Assert.Contains("/System/Library/Fonts", folders);
            Assert.Contains("/Library/Fonts", folders);
        }

        Assert.AreEqual(folders.Count, folders.Distinct(StringComparer.Ordinal).Count(), "A folder is listed once.");
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertFace(FontProvider provider, bool bold, bool italic, string subfamily, bool synthBold, bool synthItalic)
    {
        FontResolution resolution = provider.Resolve(new FontRequest("Family", bold, italic));

        string message = $"bold {bold}, italic {italic}";
        Assert.AreEqual(subfamily, resolution.Face!.SubfamilyName, message);
        Assert.AreEqual(synthBold, resolution.SyntheticBold, message);
        Assert.AreEqual(synthItalic, resolution.SyntheticItalic, message);
    }

    private static FontProvider ProviderOf(params byte[][] fonts)
    {
        var options = new FontOptions { Sources = new FontSources { MemoryFonts = [.. fonts.Select(static f => (ReadOnlyMemory<byte>)f)], IncludeSystemFonts = false } };
        return FontProvider.Create(options);
    }

    private static FontFace Face(byte[] font)
    {
        return Assert.ContainsSingle(FontFace.Load(font));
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

    private static byte[] Cmap(int first, int last)
    {
        // The fixture fonts have three glyphs: every run of three code points maps to glyphs 1 to 3.
        var segments = new List<TableBytes.Segment>();
        for (int start = first; start <= last; start += 3)
        {
            segments.Add(new TableBytes.Segment(start, Math.Min(start + 2, last), 1 - start));
        }

        segments.Add(new TableBytes.Segment(0xFFFF, 0xFFFF, 1));
        return TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([.. segments])));
    }

    private string WriteFont(string relativePath, byte[] data)
    {
        string path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Font(string family, string subfamily = "Regular", byte[]? cmap = null, int weight = 400, ushort selection = Regular, ushort macStyle = 0)
    {
        cmap ??= Cmap(65, 67);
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
        ];
        return SfntTestFonts.Font(
            SfntTestFonts.TrueType,
            [
                ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: macStyle, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
                ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
                ("maxp", TableBytes.Maxp10(4)),
                ("hmtx", hmtx.ToArray()),
                ("cmap", cmap),
                ("loca", loca),
                ("glyf", glyf),
                ("OS/2", TableBytes.Os2(4, weight: weight, width: 5, selection: selection)),
                ("post", TableBytes.PostHeader(0x00030000).ToArray()),
                ("name", NameTable(names)),
            ]);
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
}
