// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Round trips of encrypted decks (T21.14.04, FR-PPTX-008): a deck that was opened with its password is saved with the same password, kind and parameters, and its parts are those it had. The files
/// that PowerPoint encrypted are in the corpus store; the tests make the standard-encrypted ones themselves, because no PowerPoint 2007 is available.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-008")]
[Requirement("FR-SEC-008")]
public sealed class EncryptedRoundTripTests
{
    private const string Password = "Test-Password-1";

    /// <summary>The own deck and each deck of the corpus that a consumer opens, once with each kind of encryption.</summary>
    public static IEnumerable<object[]> Decks()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed and not feature:encryption-agile").Select(static f => f.Id).Prepend("own")
            .SelectMany(static id => (object[][])[[id, EncryptionKind.Agile], [id, EncryptionKind.Standard]]);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SaveWithoutEdits_KeepsThePartsAndTheEncryption(string id, EncryptionKind kind)
    {
        byte[] first;
        using (var plain = Presentation.Load(new MemoryStream(Input(id))))
        {
            using var password = SecretValue.FromChars(Password);
            plain.Security.SetPassword(password, kind == EncryptionKind.Agile ? new EncryptionSettings { SpinCount = 10_000 } : new EncryptionSettings { Kind = kind });
            first = Save(plain);
        }

        using Presentation loaded = Load(first, Password);
        byte[] second = Save(loaded);
        using Presentation again = Load(second, Password);

        Assert.AreEqual(kind, again.Security.Encryption?.Kind);
        Assert.AreEqual(loaded.Security.Encryption, again.Security.Encryption);
        CollectionAssert.AreNotEqual(first, second, "Every save draws new salts.");
        Dictionary<string, string> before = PlainParts(first, Password);
        Dictionary<string, string> after = PlainParts(second, Password);
        CollectionAssert.AreEquivalent(before.ToArray(), after.ToArray());
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FilesOfPowerPoint_KeepTheirPartsAndTheirEncryption()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
        foreach (JsonElement entry in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            string password = entry.GetProperty("password").GetString()!;
            byte[] source = Input(entry.GetProperty("corpusId").GetString()!);

            using Presentation loaded = Load(source, password);
            byte[] saved = Save(loaded);

            using Presentation again = Load(saved, password);
            Assert.AreEqual(loaded.Security.Encryption, again.Security.Encryption);
            CollectionAssert.AreEquivalent(PlainParts(source, password).ToArray(), PlainParts(saved, password).ToArray());
        }
    }

    private static Presentation Load(byte[] file, string password)
    {
        return Presentation.Load(new MemoryStream(file, writable: false), new LoadOptions { Password = SecretValue.FromChars(password) });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // What the container holds, seen through the public API: the deck without its password. Only the presentation part is written again for that, in the same way for each file.
    private static Dictionary<string, string> PlainParts(byte[] file, string password)
    {
        using Presentation presentation = Load(file, password);
        presentation.Security.RemovePassword();
        using var zip = new ZipArchive(new MemoryStream(Save(presentation), writable: false));
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream content = entry.Open();
            parts.Add(entry.FullName, Convert.ToHexString(SHA256.HashData(content)));
        }

        return parts;
    }

    private static byte[] Input(string id)
    {
        if (id == "own")
        {
            return new RepairDeck().Build().Build();
        }

        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static string ManifestPath()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return Path.Combine(directory!, "corpus", "security", "ooxml-agile", "manifest.json");
    }
}
