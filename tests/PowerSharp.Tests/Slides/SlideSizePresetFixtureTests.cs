// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// The dimensions of the slide size presets against the decks that PowerPoint saved for them (T07.13.04, TR-DOM-013). The decks are the corpus files with the
/// manual tag <c>slide-size-preset:&lt;preset&gt;</c>, one blank slide each, landscape; without them the tests are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-082")]
[Requirement("TR-DOM-013")]
public sealed class SlideSizePresetFixtureTests
{
    private const string TagPrefix = "slide-size-preset:";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    [DataRow(SlideSizePreset.Screen4x3)]
    [DataRow(SlideSizePreset.Letter)]
    [DataRow(SlideSizePreset.A4)]
    [DataRow(SlideSizePreset.Slide35mm)]
    [DataRow(SlideSizePreset.Overhead)]
    [DataRow(SlideSizePreset.Banner)]
    [DataRow(SlideSizePreset.Ledger)]
    [DataRow(SlideSizePreset.A3)]
    [DataRow(SlideSizePreset.B4Iso)]
    [DataRow(SlideSizePreset.B5Iso)]
    [DataRow(SlideSizePreset.B4Jis)]
    [DataRow(SlideSizePreset.B5Jis)]
    [DataRow(SlideSizePreset.HagakiCard)]
    [DataRow(SlideSizePreset.Screen16x9)]
    [DataRow(SlideSizePreset.Screen16x10)]
    [DataRow(SlideSizePreset.Widescreen)]
    public void FromPreset_IsTheSizePowerPointSaves(SlideSizePreset preset)
    {
        string tag = TagPrefix + preset.ToString().ToLowerInvariant();
        PowerSharp.Testing.Corpus.CorpusFile? file = CorpusApi.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.ManualTags.Contains(tag, StringComparer.Ordinal));
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("No cached corpus deck has the manual tag " + tag + "; run: " + CorpusApi.FetchCommand);
        }

        byte[] deck = file.ReadAllBytes();
        using var zip = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
        using Stream part = zip.GetEntry("ppt/presentation.xml")!.Open();
        XElement size = XDocument.Load(part).Root!.Element(s_p + "sldSz")!;
        var expected = SlideSize.FromPreset(preset);

        Assert.AreEqual(expected.Width.Emu, (long)size.Attribute("cx")!);
        Assert.AreEqual(expected.Height.Emu, (long)size.Attribute("cy")!);
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false));
        Assert.AreEqual(expected, presentation.SlideSize);
    }
}
