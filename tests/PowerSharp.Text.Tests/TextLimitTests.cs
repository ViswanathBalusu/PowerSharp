// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests;

/// <summary>
/// The limits of fonts, shaping and layout (T12.21.01, FR-LYT-430, FR-LYT-434, FR-LYT-043, FR-LYT-153, chapter 12 section 8.2): the
/// registered defaults, the arithmetic of the decompression and shaping budgets, PS1201 and PS1220 for every limit that is exceeded
/// without failing anything else, and the guard of font discovery against deep trees, link cycles and huge folders. The expected
/// numbers are typed from the table of the spec, not read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextLimitTests
{
    private const long Mebibyte = 1024 * 1024;

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void All_RegistersEveryLimitOfSection82WithItsDefault()
    {
        (string Name, long Default)[] expected =
        [
            ("Font.MaxFileSize", 536_870_912),
            ("Font.MaxFilesScanned", 20_000),
            ("Font.MaxDirectoryDepth", 32),
            ("Font.MaxTables", 512),
            ("Font.MaxCompositeDepth", 16),
            ("Font.MaxCompositeComponents", 1_024),
            ("Font.MaxCharstringOperations", 65_536),
            ("Font.MaxDecompressedSize", 268_435_456),
            ("Shaping.MaxNestingLevel", 64),
            ("Shaping.MaxOperationsFactor", 1_024),
            ("Shaping.MaxBufferFactor", 32),
            ("Layout.MaxLinesPerBody", 100_000),
            ("Layout.MaxColorGlyphDepth", 32),
            ("Layout.MaxColorGlyphPaints", 16_384),
        ];

        Assert.HasCount(expected.Length, TextLimits.All);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Name, TextLimits.All[i].Id.Name);
            Assert.AreEqual(expected[i].Default, TextLimits.All[i].Default, expected[i].Name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(TextLimits.All[i].Unit), expected[i].Name);
        }

        Assert.AreEqual(expected.Length, TextLimits.All.Select(static limit => limit.Id.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(100, TextLimits.MaxDecompressionRatio);
        Assert.AreEqual(16_384L, TextLimits.ShapingMinOperations);
        Assert.AreEqual("Font.MaxFileSize", TextLimits.FontMaxFileSizeId.Name);
        Assert.AreEqual("Font.MaxFilesScanned", TextLimits.FontMaxFilesScannedId.Name);
        Assert.AreEqual("Font.MaxDirectoryDepth", TextLimits.FontMaxDirectoryDepthId.Name);
        Assert.AreEqual("Font.MaxDecompressedSize", TextLimits.FontMaxDecompressedSizeId.Name);
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void TheParsersEnforceTheNumbersOfTheRegistry()
    {
        long[] enforced = [TableSource.MaxFileSize, SfntDirectory.MaxTables, GlyfTable.MaxCompositeDepth, GlyfTable.MaxCompositeComponents, Type2Interpreter.MaxOperations];
        long[] expected = [512 * Mebibyte, 512, 16, 1_024, 65_536];

        CollectionAssert.AreEqual(expected, enforced);
    }

    // ------------------------------------------------------------------ the budgets

    [TestMethod]
    [Requirement("FR-LYT-430")]
    [DataRow(-5L, 0L)]
    [DataRow(0L, 0L)]
    [DataRow(1L, 100L)]
    [DataRow(1_000L, 100_000L)]
    [DataRow(2_684_354L, 268_435_400L)]
    [DataRow(2_684_355L, 268_435_456L)]
    [DataRow(1_000_000_000L, 268_435_456L)]
    [DataRow(long.MaxValue, 268_435_456L)]
    public void MaxDecompressedBytes_IsTheSmallerOfTheSizeAndTheRatio(long compressed, long expected)
    {
        Assert.AreEqual(expected, TextLimits.MaxDecompressedBytes(compressed));
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void RequireDecompressedSize_ReportsPS1201OnlyAboveTheLimit()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        TextLimits.RequireDecompressedSize(reporter, "a.woff2", 1_000, 100_000);
        TextLimits.RequireDecompressedSize(reporter, "a.woff2", 3_000_000, 256 * Mebibyte);
        Assert.AreEqual(0, sink.Count);

        CorruptDocumentException ratio = Assert.ThrowsExactly<CorruptDocumentException>(() => TextLimits.RequireDecompressedSize(reporter, "a.woff2", 1_000, 100_001));
        Assert.AreEqual("PS1201", ratio.Code.Value);
        Assert.AreEqual("a.woff2", ratio.PartName);
        Assert.Contains("Font.MaxDecompressedSize", ratio.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));

        Assert.ThrowsExactly<CorruptDocumentException>(() => TextLimits.RequireDecompressedSize(reporter, "b.woff2", 3_000_000, (256 * Mebibyte) + 1));
        Assert.ThrowsExactly<CorruptDocumentException>(() => TextLimits.RequireDecompressedSize(reporter, "c.woff2", 0, 1));
        Assert.Throws<ArgumentNullException>(() => TextLimits.RequireDecompressedSize(null!, "d", 1, 1));
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    [DataRow(-1, 16_384L)]
    [DataRow(0, 16_384L)]
    [DataRow(1, 16_384L)]
    [DataRow(16, 16_384L)]
    [DataRow(17, 17_408L)]
    [DataRow(1_000, 1_024_000L)]
    [DataRow(int.MaxValue, 2_199_023_254_528L)]
    public void MaxShapingOperations_IsAThousandAndTwentyFourPerCharacterWithAFloor(int characters, long expected)
    {
        Assert.AreEqual(expected, TextLimits.MaxShapingOperations(characters));
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    [DataRow(-1, 0L)]
    [DataRow(0, 0L)]
    [DataRow(1, 32L)]
    [DataRow(250, 8_000L)]
    [DataRow(int.MaxValue, 68_719_476_704L)]
    public void MaxShapingGlyphs_IsThirtyTwoPerCharacter(int characters, long expected)
    {
        Assert.AreEqual(expected, TextLimits.MaxShapingGlyphs(characters));
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void ReportShapingLimitExceeded_ReportsPS1220OncePerKind()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        TextLimits.ReportShapingLimitExceeded(reporter, null, bufferLimit: false);
        TextLimits.ReportShapingLimitExceeded(reporter, null, bufferLimit: false);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1220"));

        TextLimits.ReportShapingLimitExceeded(reporter, new DiagnosticLocation(SlideIndex: 3), bufferLimit: true);
        IReadOnlyList<Diagnostic> reported = SfntTestFonts.Of(sink, "PS1220");
        Assert.HasCount(2, reported);
        Assert.AreEqual(DiagnosticSeverity.Warning, reported[0].Severity);
        Assert.AreEqual(3, reported[1].Location?.SlideIndex);
        Assert.Throws<ArgumentNullException>(() => TextLimits.ReportShapingLimitExceeded(null!, null, false));
    }

    // ------------------------------------------------------------------ a face over a limit is unusable, the others are not

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void Load_FaceWithTooManyTables_IsSkippedWithPS1201AndTheOtherFaceLoads()
    {
        List<(string Tag, byte[] Data)> good = ReadTables(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes());
        List<(string Tag, byte[] Data)> bloated = [];
        for (int i = 0; i <= TextLimits.MaxTables; i++)
        {
            bloated.Add(("x" + i.ToString("D3", CultureInfo.InvariantCulture), [(byte)i]));
        }

        byte[] collection = SfntTestFonts.Collection(1, [bloated, good]);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(collection, new FontLoadOptions { Diagnostics = sink, SourceName = "mixed.ttc" });

        Assert.HasCount(1, faces, "Only the face above Font.MaxTables is unusable.");
        Assert.AreEqual("Noto Sans Hebrew", faces[0].FamilyName);
        Assert.AreEqual(1, faces[0].Id.FaceIndex);
        IReadOnlyList<Diagnostic> unusable = SfntTestFonts.Of(sink, "PS1201");
        Assert.HasCount(1, unusable);
        Assert.AreEqual("mixed.ttc", unusable[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void FromBlob_FileAboveTheLimit_IsUnusableAndTheLimitItselfIsAccepted()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.AreEqual(536_870_912L, TableSource.FromBlob(new LengthOnlyBlob(536_870_912L), reporter, "big.ttf").Length);
        Assert.AreEqual(0, sink.Count);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => TableSource.FromBlob(new LengthOnlyBlob(536_870_913L), reporter, "big.ttf"));
        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    // ------------------------------------------------------------------ discovery

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void Admit_DepthBeyondTheLimit_IsTooDeep()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var guard = new DirectoryTraversalGuard(reporter, static path => path);

        Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit("/fonts", 0));
        Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit("/fonts/d32", 32), "The limit is 32 levels below the folder that discovery started in.");
        Assert.AreEqual(DirectoryAdmission.TooDeep, guard.Admit("/fonts/d33", 33));
        Assert.AreEqual(DirectoryAdmission.TooDeep, guard.Admit("/fonts/d33", int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => guard.Admit("/x", -1));
        Assert.Throws<ArgumentNullException>(() => guard.Admit(null!, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void Admit_LinkBackToAnAncestorOrToADirectoryThatWasEntered_IsACycle()
    {
        // A fake file system: /fonts/a/loop links to /fonts, /fonts/alias links to /fonts/a, and /fonts/self links to itself.
        var links = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/fonts/a/loop"] = "/fonts",
            ["/fonts/alias"] = "/fonts/a",
            ["/fonts/self"] = "/fonts/self",
        };
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var guard = new DirectoryTraversalGuard(reporter, path => links.TryGetValue(path, out string? target) ? target : path);

        Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit("/fonts", 0));
        Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit("/fonts/a", 1));
        Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit("/fonts/a/loop", 2));
        Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit("/fonts/alias", 1), "A directory is scanned once however many links lead to it.");
        Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit("/fonts/self", 1), "The first visit of a link to itself enters it.");
        Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit("/fonts/self", 1));
        Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit("/fonts", 0));
        Assert.AreEqual(0, sink.Count, "A skipped directory is not a diagnostic.");
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void Admit_SymbolicLinkLoopsOnTheFileSystem_AreDetected()
    {
        string root = Path.Combine(Path.GetTempPath(), "ps-textlimits-" + Guid.NewGuid().ToString("N"));
        string sub = Path.Combine(root, "a", "b");
        Directory.CreateDirectory(sub);
        try
        {
            string up = Path.Combine(sub, "up");
            string self = Path.Combine(root, "self");
            try
            {
                Directory.CreateSymbolicLink(up, root);
                Directory.CreateSymbolicLink(self, self);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                Assert.Inconclusive("Symbolic links cannot be created here: " + exception.Message);
                return;
            }

            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            var guard = new DirectoryTraversalGuard(reporter);

            Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit(root, 0));
            Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit(Path.Combine(root, "a"), 1));
            Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit(sub, 2));
            Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit(up, 3), "A link to an ancestor is a cycle.");
            Assert.AreEqual(DirectoryAdmission.Enter, guard.Admit(self, 1), "A link that cannot be resolved keeps its own path.");
            Assert.AreEqual(DirectoryAdmission.Cycle, guard.Admit(self, 1));
        }
        finally
        {
            DeleteTree(root);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void ResolveRealPath_PlainDirectory_IsItsFullPathWithoutATrailingSeparator()
    {
        string root = Path.Combine(Path.GetTempPath(), "ps-textlimits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string expected = Path.GetFullPath(root);

            Assert.AreEqual(expected, DirectoryTraversalGuard.ResolveRealPath(root));
            Assert.AreEqual(expected, DirectoryTraversalGuard.ResolveRealPath(root + Path.DirectorySeparatorChar));
            Assert.AreEqual(expected, DirectoryTraversalGuard.ResolveRealPath(Path.Combine(root, "x", "..")));
            string filesystemRoot = Path.GetPathRoot(expected)!;
            Assert.AreEqual(filesystemRoot, DirectoryTraversalGuard.ResolveRealPath(filesystemRoot), "A root keeps its separator.");
            Assert.AreEqual(Path.Combine(expected, "missing"), DirectoryTraversalGuard.ResolveRealPath(Path.Combine(root, "missing")));
        }
        finally
        {
            DeleteTree(root);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void TryAdmitFile_StopsAtTheFileLimitWithOnePS1209()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var guard = new DirectoryTraversalGuard(reporter, static path => path);

        for (int i = 0; i < 20_000; i++)
        {
            Assert.IsTrue(guard.TryAdmitFile("f.ttf", 1_000));
        }

        Assert.AreEqual(20_000, guard.FilesScanned);
        Assert.IsFalse(guard.IsStopped);
        Assert.AreEqual(0, sink.Count);

        Assert.IsFalse(guard.TryAdmitFile("one-too-many.ttf", 1_000));
        Assert.IsTrue(guard.IsStopped);
        Assert.IsFalse(guard.TryAdmitFile("another.ttf", 1_000));

        IReadOnlyList<Diagnostic> stopped = SfntTestFonts.Of(sink, "PS1209");
        Assert.HasCount(1, stopped);
        Assert.AreEqual(DiagnosticSeverity.Info, stopped[0].Severity);
        Assert.AreEqual("one-too-many.ttf", stopped[0].Location?.PartName);
        Assert.AreEqual(20_000, guard.FilesScanned);
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    [Requirement("FR-LYT-430")]
    public void TryAdmitFile_FileAboveTheSizeLimit_IsSkippedWithPS1201AndTheWalkGoesOn()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var guard = new DirectoryTraversalGuard(reporter, static path => path);

        Assert.IsTrue(guard.TryAdmitFile("at-limit.ttf", 536_870_912L));
        Assert.AreEqual(0, sink.Count);

        Assert.IsFalse(guard.TryAdmitFile("huge.ttf", 536_870_913L));
        Assert.IsFalse(guard.TryAdmitFile("huge2.ttf", long.MaxValue));
        Assert.IsTrue(guard.TryAdmitFile("small.ttf", 1));

        Assert.IsFalse(guard.IsStopped);
        Assert.AreEqual(4, guard.FilesScanned, "A skipped file counts as scanned.");
        IReadOnlyList<Diagnostic> unusable = SfntTestFonts.Of(sink, "PS1201");
        Assert.HasCount(2, unusable);
        Assert.AreEqual("huge.ttf", unusable[0].Location?.PartName);
        Assert.AreEqual("huge2.ttf", unusable[1].Location?.PartName);
        Assert.Throws<ArgumentNullException>(() => guard.TryAdmitFile(null!, 1));
        Assert.Throws<ArgumentNullException>(() => new DirectoryTraversalGuard(null!));
    }

    // ------------------------------------------------------------------ helpers

    private static void DeleteTree(string root)
    {
        try
        {
            // Links are removed first, so that the delete does not follow them.
            foreach (string directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
            {
                var info = new DirectoryInfo(directory);
                if (info.LinkTarget is not null)
                {
                    info.Delete();
                }
            }

            Directory.Delete(root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The temporary folder stays; it is empty of fonts and the operating system cleans it up.
        }
    }

    /// <summary>Reads the tables of a font file straight from its table directory.</summary>
    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = font.AsSpan(12 + (16 * i), 16);
            string tag = System.Text.Encoding.Latin1.GetString(record[..4]);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }

    /// <summary>A blob that states a length and cannot be read.</summary>
    private sealed class LengthOnlyBlob : IBlobSource
    {
        public LengthOnlyBlob(long length)
        {
            Length = length;
        }

        public long Length { get; }

        public Stream OpenRead()
        {
            throw new NotSupportedException();
        }
    }
}
