// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Bombs;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// The damaged-archive corpus of ZIP recovery (T06.07.04, FR-PKG-080, FR-PKG-081, FR-PKG-082, FR-PKG-083; spec 06 section 6.4): generated variants of
/// two base decks, each truncated at ten places, with the central directory removed in three ways, with a garbage prefix and with a corrupted
/// local header, are opened with every recovery mode and must give exactly the parts that <c>corpus/damaged/manifest.json</c> lists. The archives are
/// not committed: <c>tools/bombs/GenerateDamagedZips.cs</c> generates them from literals, and these tests regenerate them in process and check their
/// sizes and SHA-256 hashes against the manifest, so a change of the generator shows up as a manifest change in review. The decks are built with the
/// ZIP builder of the test utilities and read with <see cref="ZipArchive"/>, never with the code under test.
/// </summary>
[TestClass]
[Requirement("FR-PKG-080")]
[Requirement("FR-PKG-083")]
public sealed class DamagedArchiveTests
{
    private const string ManifestFile = "Fixtures/damaged-manifest.json";

    private static readonly Lazy<IReadOnlyDictionary<string, DamagedArchive>> s_generated = new(
        static () => DamagedZipGenerator.Generate().ToDictionary(static a => a.Id, StringComparer.Ordinal));

    private static readonly Lazy<Manifest> s_manifest = new(static () => Manifest.Load(Path.Combine(AppContext.BaseDirectory, ManifestFile)));

    /// <summary>The identifiers of the archives of the committed manifest, one test case each.</summary>
    public static IEnumerable<object[]> ArchiveIds => s_manifest.Value.Archives.Select(static a => new object[] { a.Id });

    private sealed record ManifestPart(string Name, long Size, string Sha256);

    private sealed record ManifestDeck(string Id, string Format, long Size, IReadOnlyList<ManifestPart> Parts);

    private sealed record ManifestExpectation(bool Opens, bool Recovered, bool TruncatedEntry, IReadOnlyList<string> Parts);

    private sealed record ManifestArchive(
        string Id,
        string Deck,
        string Damage,
        long? Offset,
        long Size,
        string Sha256,
        ManifestExpectation OnFailure,
        ManifestExpectation Always);

    private sealed class Manifest
    {
        private Manifest(string text, IReadOnlyList<ManifestDeck> decks, IReadOnlyList<ManifestArchive> archives)
        {
            Text = text;
            Decks = decks;
            Archives = archives;
        }

        public string Text { get; }

        public IReadOnlyList<ManifestDeck> Decks { get; }

        public IReadOnlyList<ManifestArchive> Archives { get; }

        public static Manifest Load(string path)
        {
            string text = File.ReadAllText(path);
            using var document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            List<ManifestDeck> decks = [];
            foreach (JsonElement deck in root.GetProperty("decks").EnumerateArray())
            {
                decks.Add(new ManifestDeck(
                    deck.GetProperty("id").GetString()!,
                    deck.GetProperty("format").GetString()!,
                    deck.GetProperty("size").GetInt64(),
                    [.. deck.GetProperty("parts").EnumerateArray().Select(static p => new ManifestPart(
                        p.GetProperty("name").GetString()!,
                        p.GetProperty("size").GetInt64(),
                        p.GetProperty("sha256").GetString()!))]));
            }

            List<ManifestArchive> archives = [];
            foreach (JsonElement archive in root.GetProperty("archives").EnumerateArray())
            {
                ManifestExpectation onFailure = ReadExpectation(archive.GetProperty("onFailure"));
                ManifestExpectation always = archive.TryGetProperty("always", out JsonElement alwaysElement) ? ReadExpectation(alwaysElement) : onFailure;
                archives.Add(new ManifestArchive(
                    archive.GetProperty("id").GetString()!,
                    archive.GetProperty("deck").GetString()!,
                    archive.GetProperty("damage").GetString()!,
                    archive.TryGetProperty("offset", out JsonElement offset) ? offset.GetInt64() : null,
                    archive.GetProperty("size").GetInt64(),
                    archive.GetProperty("sha256").GetString()!,
                    onFailure,
                    always));
            }

            return new Manifest(text, decks, archives);
        }

        private static ManifestExpectation ReadExpectation(JsonElement element)
        {
            return new ManifestExpectation(
                element.GetProperty("opens").GetBoolean(),
                element.GetProperty("recovered").GetBoolean(),
                element.GetProperty("truncatedEntry").GetBoolean(),
                [.. element.GetProperty("parts").EnumerateArray().Select(static p => p.GetString()!)]);
        }
    }

    private sealed record Opened(string[] Parts, bool WasRecovered, string[] Codes, byte[][] Contents);

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits limits)
    {
        return new OperationScope(limits, new DiagnosticsReporter(sink));
    }

    // Opens the archive and reads every entry that can be read to its end (which checks its CRC-32 and size).
    private static Opened Open(byte[] archive, ZipRecoveryMode mode, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, limits ?? ResourceLimits.Server);
        using var reader = ZipPackageReader.Open(stream, scope, mode);
        List<string> names = [];
        List<byte[]> contents = [];
        foreach (ZipPackageEntry entry in reader.Entries.Where(static e => e.IsReadable))
        {
            names.Add(entry.Name);
            using Stream data = reader.OpenEntry(entry);
            using var copy = new MemoryStream();
            data.CopyTo(copy);
            contents.Add(copy.ToArray());
        }

        return new Opened([.. names], reader.WasRecovered, [.. sink.Diagnostics.Select(static d => d.Code.Value)], [.. contents]);
    }

    private static string[] FailedCodes(byte[] archive, ZipRecoveryMode mode, out CorruptDocumentException exception)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server);
        exception = Assert.ThrowsExactly<CorruptDocumentException>(() => ZipPackageReader.Open(stream, scope, mode));
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static void AssertRecoveryCodes(string[] codes, ManifestExpectation expected)
    {
        Assert.AreEqual(expected.Recovered ? 1 : 0, codes.Count(static c => c == "PS0615"), "PS0615: " + string.Join(", ", codes));
        Assert.AreEqual(expected.TruncatedEntry ? 1 : 0, codes.Count(static c => c == "PS0616"), "PS0616: " + string.Join(", ", codes));
        Assert.AreEqual(0, codes.Count(static c => c == "PS0617"), "PS0617 is reported against a central directory, which recovery does not read: " + string.Join(", ", codes));
    }

    private static void AssertMode(DamagedArchive archive, ManifestArchive entry, ZipRecoveryMode mode, ManifestExpectation expected, ResourceLimits? limits = null)
    {
        string label = entry.Id + " with " + mode;
        if (!expected.Opens)
        {
            string[] failedCodes = FailedCodes(archive.Bytes, mode, out CorruptDocumentException exception);
            Assert.AreEqual("PS0610", exception.Code.Value, label);
            AssertRecoveryCodes(failedCodes, expected);
            return;
        }

        Opened opened = Open(archive.Bytes, mode, limits);

        CollectionAssert.AreEqual(expected.Parts.ToArray(), opened.Parts, label + ": the surviving parts");
        Assert.AreEqual(expected.Recovered, opened.WasRecovered, label + ": WasRecovered");
        AssertRecoveryCodes(opened.Codes, expected);
        for (int i = 0; i < opened.Parts.Length; i++)
        {
            DeckPart part = archive.Deck.Parts.Single(p => p.Name == opened.Parts[i]);
            CollectionAssert.AreEqual(part.Data, opened.Contents[i], label + ": the content of " + part.Name);
        }
    }

    // ---- the generator and the manifest ----

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Manifest_IsWhatTheGeneratorWrites()
    {
        string regenerated = DamagedZipGenerator.BuildManifest([.. s_generated.Value.Values]);

        Assert.AreEqual(regenerated, s_manifest.Value.Text.Replace("\r\n", "\n", StringComparison.Ordinal), "Run tools/bombs/GenerateDamagedZips.cs and commit corpus/damaged/manifest.json.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Generator_WritesTheSameBytesEveryTime_AndTheManifestHashesThem()
    {
        IReadOnlyList<DamagedArchive> again = DamagedZipGenerator.Generate();

        Assert.HasCount(s_manifest.Value.Archives.Count, again);
        foreach (ManifestArchive entry in s_manifest.Value.Archives)
        {
            DamagedArchive archive = s_generated.Value[entry.Id];
            Assert.AreEqual(entry.Size, archive.Bytes.Length, entry.Id + ": size");
            Assert.AreEqual(entry.Sha256, Sha256(archive.Bytes), entry.Id + ": SHA-256");
            Assert.AreEqual(entry.Sha256, again.Single(a => a.Id == entry.Id).Sha256, entry.Id + ": a second run");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Manifest_HasTenTruncationsPerDeck_AndEveryKindOfDamage()
    {
        foreach (ManifestDeck deck in s_manifest.Value.Decks)
        {
            ManifestArchive[] ofDeck = [.. s_manifest.Value.Archives.Where(a => a.Deck == deck.Id)];
            ManifestArchive[] truncations = [.. ofDeck.Where(static a => a.Damage == "truncate")];

            Assert.HasCount(DamagedZipGenerator.TruncationCount, truncations, deck.Id);
            Assert.HasCount(DamagedZipGenerator.TruncationCount, truncations.Select(static a => a.Offset).Distinct().ToArray(), deck.Id + ": distinct offsets");
            foreach (ManifestArchive truncation in truncations)
            {
                Assert.IsTrue(truncation.Offset is > 0 && truncation.Offset < deck.Size, truncation.Id + ": the cut lies inside the archive");
                Assert.AreEqual(truncation.Offset, truncation.Size, truncation.Id + ": the archive ends at the cut");
            }

            string[] damages = [.. ofDeck.Select(static a => a.Damage).Distinct()];
            foreach (string required in new[] { "none", "truncate", "central-directory-removed", "central-directory-and-end-record-removed", "central-directory-zeroed", "garbage-prefix", "corrupted-local-header", "corrupted-local-header-without-central-directory" })
            {
                CollectionAssert.Contains(damages, required, deck.Id);
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void BaseDecks_AreValidArchives_ThatZipArchiveReadsToTheContentOfTheManifest()
    {
        foreach (ManifestDeck deck in s_manifest.Value.Decks)
        {
            DamagedArchive intact = s_generated.Value[deck.Id + "/none"];
            Assert.AreEqual(deck.Size, intact.Bytes.Length, deck.Id);

            using var stream = new MemoryStream(intact.Bytes, writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            Assert.HasCount(deck.Parts.Count, zip.Entries, deck.Id);
            for (int i = 0; i < deck.Parts.Count; i++)
            {
                ZipArchiveEntry entry = zip.Entries[i];
                Assert.AreEqual(deck.Parts[i].Name, entry.FullName, deck.Id);
                using Stream data = entry.Open();
                using var copy = new MemoryStream();
                data.CopyTo(copy);
                Assert.AreEqual(deck.Parts[i].Size, copy.Length, deck.Id + "/" + entry.FullName + ": size");
                Assert.AreEqual(deck.Parts[i].Sha256, Sha256(copy.ToArray()), deck.Id + "/" + entry.FullName + ": SHA-256");
            }
        }
    }

    // ---- recovery ----

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-082")]
    [DynamicData(nameof(ArchiveIds))]
    public void OnFailure_FindsExactlyTheSurvivingPartsOfTheManifest(string id)
    {
        ManifestArchive entry = s_manifest.Value.Archives.Single(a => a.Id == id);

        AssertMode(s_generated.Value[id], entry, ZipRecoveryMode.OnFailure, entry.OnFailure);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-082")]
    [DynamicData(nameof(ArchiveIds))]
    public void Always_FindsExactlyTheSurvivingPartsOfTheManifest(string id)
    {
        ManifestArchive entry = s_manifest.Value.Archives.Single(a => a.Id == id);

        AssertMode(s_generated.Value[id], entry, ZipRecoveryMode.Always, entry.Always);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-081")]
    [DynamicData(nameof(ArchiveIds))]
    public void OnFailure_UnderTheUntrustedPreset_FindsTheSameParts(string id)
    {
        ManifestArchive entry = s_manifest.Value.Archives.Single(a => a.Id == id);

        AssertMode(s_generated.Value[id], entry, ZipRecoveryMode.OnFailure, entry.OnFailure, ResourceLimits.Untrusted);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-082")]
    [DynamicData(nameof(ArchiveIds))]
    public void Off_ReadsTheCentralDirectoryAsItIs_AndNeverRecovers(string id)
    {
        ManifestArchive entry = s_manifest.Value.Archives.Single(a => a.Id == id);
        DamagedArchive archive = s_generated.Value[id];

        if (entry.OnFailure.Recovered)
        {
            // Everything that needs recovery has a central directory that is missing, cut off or inconsistent: PS0610 and nothing else.
            string[] codes = FailedCodes(archive.Bytes, ZipRecoveryMode.Off, out CorruptDocumentException exception);
            Assert.AreEqual("PS0610", exception.Code.Value, id);
            Assert.AreEqual(0, codes.Count(static c => c is "PS0615" or "PS0616"), id + ": " + string.Join(", ", codes));
            return;
        }

        // The archives with an intact central directory open as they do with OnFailure.
        Opened opened = Open(archive.Bytes, ZipRecoveryMode.Off);
        CollectionAssert.AreEqual(entry.OnFailure.Parts.ToArray(), opened.Parts, id);
        Assert.IsFalse(opened.WasRecovered, id);
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Manifest_TruncatedArchivesKeepAPrefixOfTheParts_InArchiveOrder()
    {
        foreach (ManifestArchive entry in s_manifest.Value.Archives.Where(static a => a.Damage == "truncate" && a.OnFailure.Opens))
        {
            string[] deckParts = [.. s_generated.Value[entry.Deck + "/none"].Deck.Parts.Select(static p => p.Name)];

            CollectionAssert.AreEqual(deckParts[..entry.OnFailure.Parts.Count], entry.OnFailure.Parts.ToArray(), entry.Id + ": a prefix of the parts of the deck");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-081")]
    public void Recovery_ObeysTheEntryLimit_BeforeAnEntryIsAdded()
    {
        DamagedArchive archive = s_generated.Value["deck-a/central-directory-and-end-record-removed"];

        using var stream = new MemoryStream(archive.Bytes, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server with { MaxPackageEntries = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipPackageReader.Open(stream, scope, ZipRecoveryMode.OnFailure));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
        CollectionAssert.Contains(sink.Diagnostics.Select(static d => d.Code.Value).ToArray(), "PS0511");
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-PKG-081")]
    public void Recovery_ObeysTheInputLimit_BeforeTheFirstRead()
    {
        DamagedArchive archive = s_generated.Value["deck-b/central-directory-and-end-record-removed"];

        using var stream = new MemoryStream(archive.Bytes, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server with { MaxInputBytes = archive.Bytes.Length - 1 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipPackageReader.Open(stream, scope, ZipRecoveryMode.Always));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
    }
}
