// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Fonts;

/// <summary>
/// The fonts of the decks that PowerPoint saved keep every byte (TR-LYT-009, T12.17.06). What PowerPoint does with the fonts that PowerSharp embeds is in
/// <c>docs/research/embedded-fonts-checks.md</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-LYT-009")]
public sealed class EmbeddedFontRoundTripTests
{
    [TestMethod]
    [DataRow("embedded-font-full", "PS Box Full", false, false)]
    [DataRow("embedded-font-full", "PS Box Full", false, true)]
    [DataRow("embedded-font-subset", "PS Box Subset", true, false)]
    [DataRow("embedded-font-subset", "PS Box Subset", true, true)]
    public void FontParts_KeepEveryByte(string name, string typeface, bool isSubset, bool isEdited)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        byte[] source = file.ReadAllBytes();
        using var presentation = Presentation.Load(source, new LoadOptions { Format = DocumentFormat.Pptx });
        EmbeddedFont font = presentation.Fonts.EmbeddedFonts.Single();
        Assert.AreEqual(typeface, font.Typeface);
        Assert.AreEqual(isSubset, font.IsSubset);
        if (isEdited)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        byte[][] expected = GetFonts(source);
        byte[][] actual = GetFonts(output.ToArray());
        Assert.HasCount(1, expected);
        Assert.HasCount(1, actual);
        CollectionAssert.AreEqual(expected[0], actual[0]);
    }

    private static byte[][] GetFonts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        return [.. zip.Entries.Where(static entry => entry.FullName.EndsWith(".fntdata", StringComparison.OrdinalIgnoreCase)).Select(Read)];
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }
}
