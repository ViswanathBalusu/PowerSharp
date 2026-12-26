// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Tests.Fonts.OpenType;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The persistent font index (T12.27.04, FR-LYT-045): the same index with and without it, change detection by path, size, time and the start of the file, and index files that
/// are damaged, forged, from another version or in a place that cannot be used.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-045")]
public sealed class FontIndexCacheTests
{
    private string _root = string.Empty;

    private string Fonts => Path.Combine(_root, "fonts");

    private string Index => Path.Combine(_root, "index");

    private FontSources Sources => new() { Folders = [Fonts], IncludeSystemFonts = false, IndexCacheDirectory = Index };

    private string IndexFile => Path.Combine(Index, FontIndexCache.GetFileName(Sources));

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ps-fontindexcache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Fonts);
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

    // ------------------------------------------------------------------ the same result

    [TestMethod]
    public void WithoutTheOption_NothingIsWritten()
    {
        Write("a.ttf", "Alpha");

        FontSources sources = Sources with { IndexCacheDirectory = null };
        Assert.IsNull(FontIndexCache.Open(sources));
        Assert.AreEqual(1, Create(sources).Count);

        CollectionAssert.AreEqual(new[] { Path.Combine(Fonts, "a.ttf") }, Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    /// <summary>The bundled fonts have every kind of fact: weights, slants, colors, a collection of names in many languages.</summary>
    [TestMethod]
    public void TheBundledFonts_AreTheSameWithAndWithoutTheIndex()
    {
        foreach (string path in TestFontFiles.Paths)
        {
            File.Copy(path, Path.Combine(Fonts, Path.GetFileName(path) + ".ttf"));
        }

        string expected = Describe(Create(Sources with { IndexCacheDirectory = null }));

        Assert.AreEqual(expected, Describe(Create(Sources)), "The run that writes the index.");
        Assert.AreEqual(TestFontFiles.Paths.Count, Found(), "Every file is found again.");
        Assert.AreEqual(expected, Describe(Create(Sources)), "The run that reads it.");
    }

    [TestMethod]
    public void Resolution_IsTheSameWithAndWithoutTheIndex()
    {
        Write("a.ttf", "Alpha");
        Write("sub/b.ttf", "Beta");
        Write("sub/c.ttf", "Alpha");
        var without = new FontOptions { Sources = Sources with { IndexCacheDirectory = null } };
        var with = new FontOptions { Sources = Sources };

        string expected = Resolve(without);
        Assert.AreEqual(expected, Resolve(with));
        Assert.IsTrue(File.Exists(IndexFile));
        Assert.AreEqual(expected, Resolve(with));
        Assert.Contains("a.ttf", expected);

        static string Resolve(FontOptions options)
        {
            using var provider = FontProvider.Create(options);
            var text = new StringBuilder();
            foreach (string family in (string[])["Alpha", "beta", "Gamma"])
            {
                foreach (bool bold in (bool[])[false, true])
                {
                    FontResolution resolution = provider.Resolve(new FontRequest(family, bold));
                    text.Append(family).Append(bold).Append(' ').Append(resolution.Face?.Id).Append(' ').Append(resolution.SyntheticBold).Append('\n');
                }
            }

            text.Append(provider.FindFallback(new FallbackRequest("a"))?.Id);
            return text.ToString();
        }
    }

    /// <summary>A name with half of a surrogate pair, which UTF-8 could not keep.</summary>
    [TestMethod]
    public void AName_IsKeptToTheCodeUnit()
    {
        var name = new FontName(1, 3, 1, 0x409, "en-US", "A\uD800B");
        FontFaceFacts facts = FactsOf("Alpha", name);
        string path = Write("a.ttf", "Alpha");
        FontFileEntry file = EntryOf(path);
        FontIndexCache cache = FontIndexCache.Open(Sources)!;
        cache.Keep(file, new FontFileBlob(path, file.Length), [facts]);
        cache.Save();

        FontFaceFacts read = Assert.ContainsSingle(FontIndexCache.Open(Sources)!.Find(file, new FontFileBlob(path, file.Length))!);

        Assert.AreEqual("A\uD800B", read.Names[0].Value);
        Assert.AreEqual("en-US", read.Names[0].LanguageTag);
        Assert.IsNull(read.PostScriptName);
    }

    /// <summary>What a font reports comes again on every start, so a file that reports something is not kept.</summary>
    [TestMethod]
    public void AFileThatReportsSomething_ReportsItOnEveryStart()
    {
        Write("good.ttf", "Good");
        File.WriteAllBytes(Path.Combine(Fonts, "bad.ttf"), [.. Enumerable.Range(0, 300).Select(static i => (byte)(i * 7))]);

        for (int start = 0; start < 3; start++)
        {
            (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
            Assert.AreEqual(1, FontIndex.Create(Sources, reporter).Count);
            Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, $"start {start}");
        }

        Assert.AreEqual(1, Found());
    }

    // ------------------------------------------------------------------ changes

    [TestMethod]
    public void NewAndDeletedFiles_ChangeTheIndex()
    {
        string first = Write("a.ttf", "Alpha");
        Assert.AreEqual("Alpha", Families());

        Write("b.ttf", "Beta");
        Assert.AreEqual("Alpha Beta", Families());
        Assert.AreEqual(2, Found());

        File.Delete(first);
        Assert.AreEqual("Beta", Families());
        Assert.AreEqual(1, Found());
        Assert.DoesNotContain("a.ttf", Encoding.Unicode.GetString(File.ReadAllBytes(IndexFile).AsSpan(1)) + Encoding.Unicode.GetString(File.ReadAllBytes(IndexFile)));
    }

    [TestMethod]
    [DataRow("Other family", false, DisplayName = "another size")]
    [DataRow("Aleph", false, DisplayName = "the same size and another time")]
    [DataRow("Aleph", true, DisplayName = "the same size and time")]
    public void AChangedFile_IsParsedAgain(string family, bool keepsTime)
    {
        string path = Write("a.ttf", "Alpha");
        DateTime time = File.GetLastWriteTimeUtc(path);
        Assert.AreEqual("Alpha", Families());
        long length = new FileInfo(path).Length;

        Write("a.ttf", family);
        File.SetLastWriteTimeUtc(path, keepsTime ? time : time.AddSeconds(5));

        Assert.AreEqual(family.Length == 5, new FileInfo(path).Length == length, "The size is what the case says.");
        Assert.AreEqual(family, Families());
        Assert.AreEqual(family, Families());
        Assert.AreEqual(1, Found());
    }

    /// <summary>The time alone is a reason too, although the font is the same.</summary>
    [TestMethod]
    public void ATouchedFile_IsParsedAgain()
    {
        string path = Write("a.ttf", "Alpha");
        Assert.AreEqual("Alpha", Families());

        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddDays(-1));

        Assert.AreEqual(0, Found());
        Assert.AreEqual("Alpha", Families());
        Assert.AreEqual(1, Found());
    }

    [TestMethod]
    public void AnUnchangedIndex_IsNotWrittenAgain()
    {
        Write("a.ttf", "Alpha");
        _ = Families();
        DateTime time = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(IndexFile, time);

        _ = Families();

        Assert.AreEqual(time, File.GetLastWriteTimeUtc(IndexFile));
    }

    [TestMethod]
    public void OtherSources_HaveAnIndexOfTheirOwn()
    {
        string path = Write("a.ttf", "Alpha");
        string own = FontIndexCache.GetFileName(Sources);

        Assert.AreEqual(own, FontIndexCache.GetFileName(Sources with { IndexCacheDirectory = "elsewhere" }));
        Assert.AreNotEqual(own, FontIndexCache.GetFileName(Sources with { IncludeSystemFonts = true }));
        Assert.AreNotEqual(own, FontIndexCache.GetFileName(Sources with { Folders = [_root] }));
        Assert.AreNotEqual(own, FontIndexCache.GetFileName(Sources with { Files = [path] }));
        Assert.AreEqual(own, FontIndexCache.GetFileName(Sources with { Folders = [Path.Combine(Fonts, "..", "fonts")] }));
    }

    // ------------------------------------------------------------------ files that cannot be trusted

    /// <summary>Every byte is changed once, also with a hash that fits again: the index is scanned anew and nothing is thrown.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnyChangedByte_GivesTheFontsOrANewScan(bool repairsHash)
    {
        string path = Write("a.ttf", "Alpha");
        _ = Families();
        byte[] content = File.ReadAllBytes(IndexFile);
        FontFileEntry file = EntryOf(path);
        for (int i = 0; i < content.Length; i++)
        {
            foreach (byte change in (byte[])[0x01, 0x80, 0xFF])
            {
                byte[] changed = [.. content];
                changed[i] ^= change;
                File.WriteAllBytes(IndexFile, repairsHash ? WithHash(changed) : changed);

                FontFaceFacts[]? faces = FontIndexCache.Open(Sources)!.Find(file, new FontFileBlob(path, file.Length));

                if (!repairsHash)
                {
                    Assert.IsNull(faces, $"byte {i}");
                }
            }
        }

        File.WriteAllBytes(IndexFile, content);
        Assert.AreEqual(1, Found());
    }

    [TestMethod]
    public void AShortenedIndex_IsWrittenAnew()
    {
        Write("a.ttf", "Alpha");
        _ = Families();
        byte[] content = File.ReadAllBytes(IndexFile);
        for (int length = 0; length < content.Length; length += 7)
        {
            File.WriteAllBytes(IndexFile, length % 2 == 0 || length < 40 ? content[..length] : WithHash(content[..length]));

            Assert.AreEqual(0, Found(), $"{length} bytes");
        }

        Assert.AreEqual("Alpha", Families());
        CollectionAssert.AreEqual(content, File.ReadAllBytes(IndexFile), "The same fonts give the same index.");
    }

    /// <summary>Counts and lengths of two billion are refused before memory is taken for them.</summary>
    [TestMethod]
    public void ForgedNumbers_TakeNoMemory()
    {
        string path = Write("a.ttf", "Alpha");
        _ = Families();
        byte[] content = File.ReadAllBytes(IndexFile);
        FontFileEntry file = EntryOf(path);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i + 4 <= content.Length - SHA256.HashSizeInBytes; i++)
        {
            foreach (int number in (int[])[int.MaxValue, int.MinValue, -1, 1 << 24])
            {
                byte[] changed = [.. content];
                BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(i), number);
                File.WriteAllBytes(IndexFile, WithHash(changed));
                _ = FontIndexCache.Open(Sources)!.Find(file, new FontFileBlob(path, file.Length));
            }
        }

        long perFile = (GC.GetAllocatedBytesForCurrentThread() - before) / (4 * (content.Length - SHA256.HashSizeInBytes));
        Assert.IsLessThan(1024 * 1024, perFile);
    }

    [TestMethod]
    public void AnIndexOfAnotherVersion_IsNotUsed()
    {
        Write("a.ttf", "Alpha");
        _ = Families();
        byte[] content = File.ReadAllBytes(IndexFile);
        Assert.AreEqual(1, BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(8)), "The version follows the 8 bytes of the signature.");

        content[8] = 2;
        File.WriteAllBytes(IndexFile, WithHash(content));

        Assert.AreEqual(0, Found());
        Assert.AreEqual("Alpha", Families());
        Assert.AreEqual(1, Found());
    }

    [TestMethod]
    public void ATooLargeIndex_IsNotRead()
    {
        Write("a.ttf", "Alpha");
        Directory.CreateDirectory(Index);
        using (FileStream stream = File.Create(IndexFile))
        {
            stream.SetLength(FontIndexCache.MaxIndexBytes + 1L);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0, Found());
        Assert.IsLessThan(4L * 1024 * 1024, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual("Alpha", Families());
        Assert.AreEqual(1, Found());
    }

    /// <summary>A file where the directory should be and a directory where the file should be leave the index in memory.</summary>
    [TestMethod]
    public void AnUnusableDirectory_ChangesNothing()
    {
        Write("a.ttf", "Alpha");
        string file = Path.Combine(_root, "file");
        File.WriteAllText(file, "text");
        Directory.CreateDirectory(IndexFile);

        Assert.AreEqual("Alpha", Families());
        Assert.AreEqual("Alpha", Families(Sources with { IndexCacheDirectory = file }));
        Assert.AreEqual("text", File.ReadAllText(file));
    }

    [TestMethod]
    public void ACancelledScan_WritesNothing()
    {
        Write("a.ttf", "Alpha");
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => FontIndex.Create(Sources, reporter, cancellationToken: cancelled.Token));

        Assert.IsFalse(Directory.Exists(Index));
    }

    /// <summary>Several providers of one process, and with them several processes, write one index: each finds the fonts, and the file is whole at the end.</summary>
    [TestMethod]
    public void ConcurrentStarts_AllFindTheFonts()
    {
        for (int i = 0; i < 5; i++)
        {
            Write($"f{i}.ttf", $"Family {i}");
        }

        string[] results = new string[16];
        Parallel.For(0, results.Length, i => results[i] = Families());

        Assert.IsTrue(results.All(static r => r == "Family 0 Family 1 Family 2 Family 3 Family 4"), string.Join('\n', results));
        _ = Families();
        Assert.AreEqual(5, Found());
        Assert.ContainsSingle(Directory.GetFiles(Index));
    }

    private static byte[] WithHash(byte[] content)
    {
        int length = Math.Max(0, content.Length - SHA256.HashSizeInBytes);
        return [.. content[..length], .. SHA256.HashData(content.AsSpan(0, length))];
    }

    private static FontFaceFacts FactsOf(string family, FontName name)
    {
        return new FontFaceFacts
        {
            FaceIndex = 0,
            FamilyName = family,
            TypographicFamilyName = null,
            SubfamilyName = "Regular",
            FullName = family,
            PostScriptName = null,
            Names = [name],
            Weight = 400,
            Stretch = PowerSharp.Graphics.Text.FontFaceStretch.Normal,
            Slope = PowerSharp.Graphics.Text.FontFaceStyle.Normal,
            IsBold = false,
            IsItalic = false,
            OutlineFormat = FontOutlineFormat.TrueType,
            EmbeddingPermissions = FontEmbeddingPermissions.Installable,
            IsSymbolFont = false,
            UnitsPerEm = 1000,
            GlyphCount = 1,
            HasMathTable = false,
            ColorFormats = ColorGlyphFormats.None,
        };
    }

    private static FontFileEntry EntryOf(string path)
    {
        var info = new FileInfo(path);
        return new FontFileEntry(path, info.Length, info.LastWriteTimeUtc, false);
    }

    private static FontIndex Create(FontSources sources)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var index = FontIndex.Create(sources, reporter);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        return index;
    }

    private static string Describe(FontIndex index)
    {
        var text = new StringBuilder();
        foreach (FontIndexEntry entry in index.Entries)
        {
            foreach (System.Reflection.PropertyInfo property in typeof(FontFaceFacts).GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
            {
                text.Append(property.Name).Append('=').Append(property.GetValue(entry.Facts) is FontName[] names ? string.Join(';', names.Select(static n => n + "/" + n.LanguageTag)) : property.GetValue(entry.Facts)).Append('\n');
            }

            text.Append(entry.Location).Append(' ').Append(entry.FileSize).Append(' ').Append(entry.LastWriteTimeUtc?.Ticks).Append(' ').Append(entry.Sequence).Append(' ').Append(entry.Origin).Append('\n');
        }

        Assert.Contains("FamilyName=", text.ToString());
        return text.ToString();
    }

    private string Families(FontSources? sources = null)
    {
        return string.Join(' ', Create(sources ?? Sources).Entries.Select(static e => e.FamilyName));
    }

    /// <summary>Counts the files whose faces come from the index, without changing it.</summary>
    private int Found()
    {
        FontIndexCache cache = FontIndexCache.Open(Sources)!;
        foreach (string path in Directory.GetFiles(Fonts, "*", SearchOption.AllDirectories))
        {
            FontFileEntry file = EntryOf(path);
            _ = cache.Find(file, new FontFileBlob(path, file.Length));
        }

        return cache.Found;
    }

    private string Write(string name, string family)
    {
        string path = Path.Combine(Fonts, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Font(family, null, ("abc", 500)));
        return path;
    }
}
