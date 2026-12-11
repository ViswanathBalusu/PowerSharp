// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip.Determinism;

/// <summary>
/// The cross-RID determinism check of the ZIP writer (T06.01.08, FR-PKG-063, TR-PKG-015): a fixed set of archives is written with
/// <see cref="DeterministicZipWriter"/> and each archive's SHA-256 is compared with <c>zip-golden.sha256</c>, which holds one value for all
/// runtimes. CI runs this test on every Tier 1 RID, so the same golden file is compared on each of them; a difference is a failure that
/// names the archive and says whether it can only come from the Deflate encoder of the runtime.
/// </summary>
/// <remarks>
/// <para>
/// The golden file has two kinds of archives. A <c>stored</c> archive contains no bytes that a Deflate encoder made (level 0, stored policy
/// for incompressible content, raw copies of data that the test builds itself), so its bytes are fixed by the writer alone and a difference
/// is a bug of the writer. A <c>deflate</c> archive contains the output of the encoder of System.IO.Compression (zlib-ng in .NET 10), whose
/// bytes are not part of its contract (decision D-034 keeps it for ZIP and PNG); a difference there is reported as an encoder difference, and
/// the golden hashes are renewed together with the runtime version that changed them.
/// </para>
/// <para>
/// To renew the file after an intended change, run this test: the failure message prints the observed lines in the format of the file.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-063")]
[Requirement("TR-PKG-015")]
public sealed class ZipDeterminismTests
{
    private const string StoredKind = "stored";
    private const string DeflateKind = "deflate";

    private static readonly Lazy<IReadOnlyList<ArchiveCase>> s_cases = new(BuildCases);

    private sealed record ArchiveCase(string Name, string Kind, Func<byte[]> Write);

    private sealed record GoldenLine(string Sha256, string Kind, string Name);

    // ---- the fixed input ----

    private static byte[] Text(string value)
    {
        return Encoding.UTF8.GetBytes(value);
    }

    private static byte[] Compressible(int length, int seed)
    {
        string[] words = ["slide", "shape", "text", "run", "paragraph", "theme", "color", "layout", "master", "notes", "<p:sp>", "</p:sp>"];
        var builder = new StringBuilder(length + 16);
        uint state = (uint)seed * 2654435761u;
        while (builder.Length < length)
        {
            state = (state * 1103515245u) + 12345u;
            builder.Append(words[(state >> 16) % (uint)words.Length]).Append(' ');
        }

        return Encoding.ASCII.GetBytes(builder.ToString(0, length));
    }

    private static byte[] Noise(int length, int seed)
    {
        // A generator of the test: the sequence of System.Random for a seed is not part of its contract either.
        byte[] data = new byte[length];
        uint state = (uint)seed * 2654435761u;
        for (int i = 0; i < data.Length; i++)
        {
            state = (state * 1664525u) + 1013904223u;
            data[i] = (byte)(state >> 24);
        }

        return data;
    }

    private static byte[] Pattern(int length, int seed)
    {
        return [.. Enumerable.Range(0, length).Select(i => (byte)(((i * 31) + (i / 97) + seed) % 251))];
    }

    private static byte[] WithSignature(byte[] signature, int length)
    {
        byte[] data = new byte[length];
        signature.CopyTo(data, 0);
        return data;
    }

    private static (string Name, byte[] Content)[] PackageEntries()
    {
        return
        [
            ("[Content_Types].xml", Text("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>")),
            ("_rels/.rels", Text("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")),
            ("ppt/presentation.xml", Compressible(5_000, 1)),
            ("ppt/slides/slide1.xml", Compressible(150_000, 2)),
            ("ppt/media/image1.bin", Noise(3_000, 3)),
            ("docProps/empty.xml", []),
        ];
    }

    private static (string Name, byte[] Content)[] UnicodeEntries()
    {
        return
        [
            ("ppt/ünïcöde.xml", Compressible(2_000, 4)),
            ("ppt/日本語.xml", Compressible(1_000, 5)),
            ("empty-one", []),
            ("empty-two", []),
        ];
    }

    private static (string Name, string? ContentType, byte[] Content)[] IncompressibleEntries()
    {
        return
        [
            ("ppt/media/image1.jpg", null, WithSignature([0xFF, 0xD8, 0xFF, 0xE0], 30_000)),
            ("ppt/media/image2.png", null, WithSignature([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 30_000)),
            ("ppt/media/hinted.bin", "image/jpeg", new byte[20_000]),
            ("ppt/media/clip.bin", "video/mp4", new byte[20_000]),
        ];
    }

    // ---- the archives ----

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static byte[] Write(ZipWriteOptions options, Action<DeterministicZipWriter, OperationScope>? body = null, Action<DeterministicZipWriter>? configure = null)
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, options, scope))
        {
            configure?.Invoke(writer);
            (body ?? WritePackage)(writer, scope);
            writer.Finish();
        }

        return output.ToArray();
    }

    private static void WritePackage(DeterministicZipWriter writer, OperationScope scope)
    {
        _ = scope;
        foreach ((string name, byte[] content) in PackageEntries())
        {
            using Stream entry = writer.CreateEntry(name);
            entry.Write(content);
        }
    }

    private static void WriteUnicode(DeterministicZipWriter writer, OperationScope scope)
    {
        _ = scope;
        foreach ((string name, byte[] content) in UnicodeEntries())
        {
            using Stream entry = writer.CreateEntry(name);
            entry.Write(content);
        }
    }

    private static void WriteIncompressible(DeterministicZipWriter writer, OperationScope scope)
    {
        _ = scope;
        foreach ((string name, string? contentType, byte[] content) in IncompressibleEntries())
        {
            using Stream entry = writer.CreateEntry(name, EntryCompression.Default, contentType);
            entry.Write(content);
        }
    }

    private static void WriteOdf(DeterministicZipWriter writer, OperationScope scope)
    {
        _ = scope;
        using (Stream mimetype = writer.CreateEntry("mimetype", EntryCompression.Store))
        {
            mimetype.Write(Text("application/vnd.oasis.opendocument.presentation"));
        }

        foreach ((string name, byte[] content) in PackageEntries())
        {
            using Stream entry = writer.CreateEntry("Content/" + name, EntryCompression.Store);
            entry.Write(content);
        }
    }

    /// <summary>An archive made by <see cref="ZipBuilder"/> whose Deflate entries are uncompressed blocks, so that no encoder made them.</summary>
    private static byte[] FixedSourceArchive()
    {
        return new ZipBuilder()
            .Add("[Content_Types].xml", PackageEntries()[0].Content)
            .Add(new ZipEntrySpec("ppt/slides/blocks.xml", Compressible(90_000, 6)) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .Add(new ZipEntrySpec("ppt/media/blocks.bin", Pattern(70_000, 2)) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .Add("docProps/empty.xml", [])
            .Build();
    }

    private static byte[] CopyRaw(byte[] source, ZipWriteOptions options, Action<DeterministicZipWriter>? configure = null)
    {
        using var input = new MemoryStream(source, writable: false);
        using OperationScope readScope = NewScope();
        var directory = ZipDirectory.Read(input, readScope);
        using var reader = new ZipReader(input, directory, readScope);
        using var output = new MemoryStream();
        using OperationScope writeScope = NewScope();
        using (var writer = new DeterministicZipWriter(output, options, writeScope))
        {
            configure?.Invoke(writer);
            foreach (ZipEntryInfo info in directory.Entries)
            {
                using RawZipEntry raw = reader.OpenRawEntry(info);
                writer.CopyRawEntry(raw);
            }

            writer.Finish();
        }

        return output.ToArray();
    }

    private static IReadOnlyList<ArchiveCase> BuildCases()
    {
        var stored = new ZipWriteOptions { CompressionLevel = 0 };
        var storedStreaming = new ZipWriteOptions { CompressionLevel = 0, Mode = ZipWriteMode.Streaming };
        var storedAlways = new ZipWriteOptions { CompressionLevel = 0, Zip64 = Zip64Mode.Always };
        ZipWriteOptions Level(int level, ZipWriteMode mode = ZipWriteMode.Buffered, Zip64Mode zip64 = Zip64Mode.IfNecessary)
        {
            return new ZipWriteOptions { CompressionLevel = level, Mode = mode, Zip64 = zip64 };
        }

        return
        [
            new("stored-buffered", StoredKind, () => Write(stored)),
            new("stored-streaming", StoredKind, () => Write(storedStreaming)),
            new("stored-zip64-always", StoredKind, () => Write(storedAlways)),
            new("stored-zip64-lowered-threshold", StoredKind, () => Write(stored, configure: static writer => writer.Zip64Threshold = 4_000)),
            new("stored-unicode-and-empty-entries", StoredKind, () => Write(stored, WriteUnicode)),
            new("stored-odf-mimetype", StoredKind, () => Write(Level(6), WriteOdf)),
            new("stored-incompressible-content", StoredKind, () => Write(Level(6), WriteIncompressible)),
            new("stored-incompressible-content-streaming", StoredKind, () => Write(Level(6, ZipWriteMode.Streaming), WriteIncompressible)),
            new("raw-copy-of-fixed-source", StoredKind, () => CopyRaw(FixedSourceArchive(), ZipWriteOptions.Default)),
            new("raw-copy-of-fixed-source-streaming", StoredKind, () => CopyRaw(FixedSourceArchive(), new ZipWriteOptions { Mode = ZipWriteMode.Streaming })),
            new("raw-copy-of-fixed-source-zip64-always", StoredKind, () => CopyRaw(FixedSourceArchive(), new ZipWriteOptions { Zip64 = Zip64Mode.Always })),
            new("raw-copy-of-fixed-source-lowered-threshold", StoredKind, () => CopyRaw(FixedSourceArchive(), ZipWriteOptions.Default, static writer => writer.Zip64Threshold = 30_000)),
            new("deflate1-buffered", DeflateKind, () => Write(Level(1))),
            new("deflate6-buffered", DeflateKind, () => Write(Level(6))),
            new("deflate9-buffered", DeflateKind, () => Write(Level(9))),
            new("deflate6-streaming", DeflateKind, () => Write(Level(6, ZipWriteMode.Streaming))),
            new("deflate6-zip64-always", DeflateKind, () => Write(Level(6, zip64: Zip64Mode.Always))),
            new("deflate6-unicode-and-empty-entries", DeflateKind, () => Write(Level(6), WriteUnicode)),
            new("deflate6-raw-copy", DeflateKind, () => CopyRaw(Write(Level(6)), ZipWriteOptions.Default)),
        ];
    }

    // ---- the golden file ----

    private static string GoldenPath()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
        return Path.Combine(root, "tests", "PowerSharp.Packaging.Tests", "Zip", "Determinism", "zip-golden.sha256");
    }

    private static List<GoldenLine> ReadGolden()
    {
        var lines = new List<GoldenLine>();
        foreach (string line in File.ReadAllLines(GoldenPath()))
        {
            string text = line.Trim();
            if (text.Length == 0 || text[0] == '#')
            {
                continue;
            }

            string[] parts = text.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.HasCount(3, parts, "A line of the golden file is '<sha256> <stored|deflate> <name>': " + text);
            lines.Add(new GoldenLine(parts[0], parts[1], parts[2]));
        }

        return lines;
    }

    private static string Sha256(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    // ---- the tests ----

    [TestMethod]
    public void Golden_EveryArchiveOfTheSet_HasTheHashOfTheGoldenFile()
    {
        List<GoldenLine> golden = ReadGolden();
        var problems = new List<string>();
        var observed = new List<string>();
        foreach (ArchiveCase archive in s_cases.Value)
        {
            string actual = Sha256(archive.Write());
            observed.Add(actual + " " + archive.Kind + " " + archive.Name);
            GoldenLine? line = golden.SingleOrDefault(g => g.Name == archive.Name);
            if (line is null)
            {
                problems.Add("The golden file has no line for '" + archive.Name + "'.");
            }
            else if (!string.Equals(line.Sha256, actual, StringComparison.Ordinal))
            {
                problems.Add(archive.Kind == StoredKind
                    ? $"'{archive.Name}' differs from the golden file (expected {line.Sha256}, written {actual}). The archive holds no bytes of a Deflate encoder, so the writer itself is not deterministic across runtimes (FR-PKG-063)."
                    : $"'{archive.Name}' differs from the golden file (expected {line.Sha256}, written {actual}). The archive holds output of the Deflate encoder of this runtime ({Environment.Version}), so the encoder of System.IO.Compression produces other bytes than the one the golden file was made with (FR-PKG-063, decision D-034).");
            }
        }

        Assert.IsEmpty(
            problems,
            Environment.NewLine + string.Join(Environment.NewLine, problems) + Environment.NewLine + "Observed, in the format of zip-golden.sha256:" + Environment.NewLine + string.Join(Environment.NewLine, observed));
    }

    [TestMethod]
    public void Golden_FileAndSetOfTheTest_ListTheSameArchivesWithTheSameKinds()
    {
        List<GoldenLine> golden = ReadGolden();

        CollectionAssert.AreEquivalent(s_cases.Value.Select(static c => c.Name).ToArray(), golden.Select(static g => g.Name).ToArray());
        foreach (GoldenLine line in golden)
        {
            Assert.AreEqual(s_cases.Value.Single(c => c.Name == line.Name).Kind, line.Kind, line.Name);
            Assert.AreEqual(64, line.Sha256.Length, line.Name);
            Assert.IsTrue(line.Sha256.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')), "Lower-case hexadecimal: " + line.Name);
        }

        Assert.AreEqual(golden.Count, golden.Select(static g => g.Name).Distinct().Count(), "A name is listed twice.");
    }

    [TestMethod]
    public void StoredArchives_ContainNoEntryThatTheDeflateEncoderMade()
    {
        foreach (ArchiveCase archive in s_cases.Value.Where(static c => c.Kind == StoredKind && !c.Name.StartsWith("raw-copy", StringComparison.Ordinal)))
        {
            byte[] bytes = archive.Write();
            using var stream = new MemoryStream(bytes, writable: false);
            using OperationScope scope = NewScope();
            var directory = ZipDirectory.Read(stream, scope);

            Assert.IsTrue(directory.Entries.All(static e => e.Method == 0), archive.Name + " has an entry that is not stored.");
        }
    }

    [TestMethod]
    public void RawCopyArchives_KeepTheDeflateBytesOfTheirSource()
    {
        byte[] source = FixedSourceArchive();

        byte[] copy = CopyRaw(source, ZipWriteOptions.Default);

        using var sourceStream = new MemoryStream(source, writable: false);
        using var copyStream = new MemoryStream(copy, writable: false);
        using OperationScope scope = NewScope();
        var sourceDirectory = ZipDirectory.Read(sourceStream, scope);
        var copyDirectory = ZipDirectory.Read(copyStream, scope);
        using var sourceReader = new ZipReader(sourceStream, sourceDirectory, scope);
        using var copyReader = new ZipReader(copyStream, copyDirectory, scope);
        for (int i = 0; i < sourceDirectory.Entries.Length; i++)
        {
            using RawZipEntry before = sourceReader.OpenRawEntry(sourceDirectory.Entries[i]);
            using RawZipEntry after = copyReader.OpenRawEntry(copyDirectory.Entries[i]);
            using var beforeBytes = new MemoryStream();
            using var afterBytes = new MemoryStream();
            before.Data.CopyTo(beforeBytes);
            after.Data.CopyTo(afterBytes);
            Assert.AreEqual(before.Method, after.Method);
            CollectionAssert.AreEqual(beforeBytes.ToArray(), afterBytes.ToArray(), before.Name);
        }

        Assert.AreEqual((ushort)8, sourceDirectory.Entries[1].Method);
    }

    [TestMethod]
    public void Archives_WrittenAgainOnAnotherThreadUnderOtherCultures_AreIdentical()
    {
        string[] cultureNames = TestGlobalization.IsInvariant ? [string.Empty] : ["tr-TR", "de-DE", "ar-SA", "ja-JP"];
        var first = s_cases.Value.ToDictionary(static c => c.Name, static c => Sha256(c.Write()));
        var differences = new List<string>();
        foreach (string cultureName in cultureNames)
        {
            var thread = new Thread(() =>
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
                foreach (ArchiveCase archive in s_cases.Value)
                {
                    if (!string.Equals(first[archive.Name], Sha256(archive.Write()), StringComparison.Ordinal))
                    {
                        lock (differences)
                        {
                            differences.Add(archive.Name + " under '" + cultureName + "'");
                        }
                    }
                }
            });
            thread.Start();
            thread.Join();
        }

        Assert.IsEmpty(differences, string.Join(", ", differences));
    }

    [TestMethod]
    public void Archives_WithTemporaryStorageInAFileOrInMemory_AreIdentical()
    {
        using var directory = new TestTempDirectory();
        var spilled = new ZipWriteOptions { TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = 1_000, TemporaryDirectory = directory.Path } };

        byte[] inMemory = Write(ZipWriteOptions.Default);
        byte[] viaFile = Write(spilled);

        CollectionAssert.AreEqual(inMemory, viaFile);
    }

    [TestMethod]
    public void Archives_OfTheSet_ReadBackThroughZipArchiveAndTheStrictReader()
    {
        foreach (ArchiveCase archive in s_cases.Value)
        {
            byte[] bytes = archive.Write();
            using (var stream = new MemoryStream(bytes, writable: false))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    using Stream content = entry.Open();
                    content.CopyTo(Stream.Null);
                }
            }

            using var source = new MemoryStream(bytes, writable: false);
            using OperationScope scope = NewScope();
            var directory = ZipDirectory.Read(source, scope);
            using var reader = new ZipReader(source, directory, scope, CrcVerification.Strict);
            foreach (ZipEntryInfo info in directory.Entries)
            {
                using Stream content = reader.OpenEntry(info);
                content.CopyTo(Stream.Null);
            }
        }
    }
}
