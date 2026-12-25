// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Pictures;

/// <summary>Every file of the picture corpus, loaded and written again part by part, has the pictures it had and the same image parts (T14.25.02, TR-IMG-014).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-IMG-014")]
public sealed class PictureRoundTripTests
{
    public static IEnumerable<string> Files()
    {
        return PictureDecks.Corpus.UndamagedIds();
    }

    public static IEnumerable<string> DamagedFiles()
    {
        return PictureDecks.Corpus.Ids().Except(PictureDecks.Corpus.UndamagedIds());
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void LoadAndSave_FileOfTheCorpus_HasNoSemanticDifference(string id)
    {
        PictureDecks.Corpus.AssertRoundTrip(id);
    }

    [TestMethod]
    [DynamicData(nameof(DamagedFiles))]
    public void LoadAndSave_DamagedFile_IsRepairedOnce(string id)
    {
        PictureDecks.Corpus.AssertRepaired(id);
    }

    // PreserveParts is the default of ImageDeduplication: each reference goes back to the part it came from, two parts with the same picture included (SR-IMG-023).
    [TestMethod]
    [Requirement("SR-IMG-023")]
    [DynamicData(nameof(Files))]
    public void LoadAndSave_FileOfTheCorpus_KeepsTheImageParts(string id)
    {
        byte[] input = PictureDecks.Corpus.ReadAllBytes(id);

        Assert.AreSequenceEqual(ImageParts(input), ImageParts(FeatureCorpus.Rewrite(input)), id);
    }

    internal static string[] ImageParts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return [.. zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal)).Select(static entry => entry.FullName + " " + Hash(entry)).Order(StringComparer.Ordinal)];
    }

    private static string Hash(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
