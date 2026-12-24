// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Verbatim copies and determinism of the PPTX writer (T21.16.04; TR-PPTX-006, TR-PPTX-007, FR-PPTX-067, FR-PPTX-073): a save without edits gives back every entry with the compressed bytes of the
/// source, <see cref="PptxSaveOptions.ForceRewrite"/> writes the parts again, and every kind of save gives the same package in each run.
/// </summary>
/// <remarks>
/// The own deck holds its parts in a form that the writer never gives them (an XML declaration in single quotes, a comment, stored entries), so that a part that was written again cannot pass for a copy.
/// The comparison between Windows and Linux is the job <c>determinism-compare</c> of <c>weekly.yml</c>: <see cref="DeterminismHashTests"/> gives it the hashes of <see cref="Subjects"/> from each system.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-006")]
[Requirement("TR-PPTX-007")]
public sealed class VerbatimAndDeterminismTests
{
    private const string Declaration = "<?xml version='1.0' encoding='utf-8'?><!-- as read -->";

    /// <summary>The saves whose hashes are compared across systems, beside the save without edits that <see cref="DeterminismSubjects"/> registers.</summary>
    internal static DeterminismSubject[] Subjects { get; } = [new("save-pptx-rewrite", SaveRewritten), new("save-pptx-edited", SaveEdited)];

    /// <summary>The own deck, and each deck of the corpus that a consumer opens.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static f => f.Id).Prepend("own");
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SaveWithoutEdits_GivesBackEveryEntryByteForByte(string id)
    {
        byte[] source = Input(id);
        Dictionary<string, Entry> before = Entries(source);
        Dictionary<string, Entry> after = Entries(DeterminismSubjects.SavePptx(source));

        string[] changed = [.. after.Where(e => !before.TryGetValue(e.Key, out Entry? entry) || !entry.IsSameAs(e.Value)).Select(static e => e.Key)];

        Assert.IsEmpty(changed, string.Join(' ', changed));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveWithForceRewrite_WritesEveryPartAgain()
    {
        byte[] source = OwnDeck();
        Dictionary<string, Entry> before = Entries(source);
        Dictionary<string, Entry> after = Entries(SaveRewritten(source));

        string[] copied = [.. after.Where(e => before.TryGetValue(e.Key, out Entry? entry) && entry.IsSameAs(e.Value)).Select(static e => e.Key)];

        Assert.IsEmpty(copied, string.Join(' ', copied));
        CollectionAssert.IsSubsetOf(before.Keys, after.Keys);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveAfterAnEditOfOneSlide_WritesThatSlideAndItsRelationshipsAlone()
    {
        byte[] source = OwnDeck();
        Dictionary<string, Entry> before = Entries(source);
        Dictionary<string, Entry> after = Entries(SaveEdited(source));

        string[] changed = [.. after.Where(e => !before.TryGetValue(e.Key, out Entry? entry) || !entry.IsSameAs(e.Value)).Select(static e => e.Key)];

        Assert.AreEqual("ppt/slides/_rels/slide1.xml.rels ppt/slides/slide1.xml", string.Join(' ', changed));
    }

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void EverySave_GivesTheSamePackageInEveryRun()
    {
        (string, byte[])[] inputs = [("own", OwnDeck()), .. DeterminismTests.Inputs()];
        foreach (DeterminismSubject subject in Subjects)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs), subject.Name);
        }
    }

    /// <summary>Loads a deck and saves it with every part written again.</summary>
    /// <param name="input">The deck.</param>
    /// <returns>The package.</returns>
    public static byte[] SaveRewritten(byte[] input)
    {
        return Save(input, static _ => { }, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });
    }

    /// <summary>Loads a deck, names its first slide and saves it.</summary>
    /// <param name="input">The deck.</param>
    /// <returns>The package.</returns>
    public static byte[] SaveEdited(byte[] input)
    {
        return Save(input, static presentation => presentation.Slides[0].Name = "edited", new SaveOptions());
    }

    private static byte[] Save(byte[] input, Action<Presentation> edit, SaveOptions options)
    {
        var load = new LoadOptions { Format = DocumentFormat.Pptx, MaxDegreeOfParallelism = EnvironmentVariation.CurrentMaxDegreeOfParallelism };
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), load);
        edit(presentation);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    private static byte[] Input(string id)
    {
        if (id == "own")
        {
            return OwnDeck();
        }

        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    // Every part as the writer names and links it, so that nothing but the form of its text differs from what a save writes.
    private static byte[] OwnDeck()
    {
        byte[] canonical = SaveRewritten(new RepairDeck().Build().Build());
        using var source = new ZipArchive(new MemoryStream(canonical, writable: false));
        using var output = new MemoryStream();
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                string text = reader.ReadToEnd();
                string body = text[(text.IndexOf("?>", StringComparison.Ordinal) + 2)..].TrimStart();
                using Stream stream = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                stream.Write(Encoding.UTF8.GetBytes(Declaration + body));
            }
        }

        return output.ToArray();
    }

    private static Dictionary<string, Entry> Entries(byte[] package)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var reader = ZipPackageReader.Open(new MemoryStream(package, writable: false), scope);
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (ZipPackageEntry entry in reader.Entries)
        {
            using RawZipEntry raw = reader.OpenRawEntry(entry);
            entries.Add(raw.Name, new Entry(raw.Method, raw.Crc32, Convert.ToHexString(SHA256.HashData(raw.Data))));
        }

        return entries;
    }

    // An entry as the archive holds it: its method, its checksum and the hash of its compressed bytes.
    private sealed record Entry(ushort Method, uint Crc32, string Hash)
    {
        public bool IsSameAs(Entry other)
        {
            return this == other;
        }
    }
}
