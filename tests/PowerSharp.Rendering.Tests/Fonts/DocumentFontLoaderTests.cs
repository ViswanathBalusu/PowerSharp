// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Embedded fonts as fonts for layout (T12.17.01). A character of the embedded font is 20 pt wide at 20 pt, one of the installed font 10 pt.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DocumentFontLoaderTests
{
    private const string Family = "Only Embedded";
    private const string ObfuscatedName = "/ppt/fonts/{1DB2A3F4-5C6D-4E7F-8091-A2B3C4D5E6F7}.odttf";

    [TestMethod]
    [Requirement("FR-LYT-049")]
    [Requirement("SR-LYT-005")]
    [DataRow("sfnt")]
    [DataRow("eot")]
    [DataRow("woff")]
    [DataRow("woff2")]
    [DataRow("obfuscated")]
    public void EveryFormat_IsUsedForLayout(string format)
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aa");
        EmbeddingTestFont.SetFont(body, Family);
        var options = new MeasureOptions { Fonts = deck.Fonts };
        Assert.AreEqual(20f, body.MeasureText(options).Bounds.Slide.Width, 0.01f);
        long version = deck.Fonts.Version;

        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(Family), EmbeddingTestFont.Store(deck.Presentation, Pack(format)), obfuscated: format == "obfuscated") { PartNames = [ObfuscatedName] });

        Assert.AreEqual(40f, body.MeasureText(options).Bounds.Slide.Width, 0.01f);
        Assert.AreEqual(version, deck.Fonts.Version);
        Assert.IsFalse(deck.Fonts.Resolve(new(Family)).IsResolved, "The provider of the caller does not change.");
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void DamagedData_IsReportedAndKept()
    {
        using var deck = new FitTestDeck();
        byte[] damaged = [1, 2, 3, 4, 5, 6, 7, 8];
        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(Family), EmbeddingTestFont.Store(deck.Presentation, damaged)));
        for (int i = 0; i < 2; i++)
        {
            var sink = new RecordingDiagnosticsSink();
            using var session = RenderSession.Create(deck.Presentation, new RenderOptions { Diagnostics = sink }, deck.Fonts);
            Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS1206"), "Every session says it.");
        }

        CollectionAssert.AreEqual(damaged, EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation))["ppt/fonts/font1.fntdata"]);
    }

    private static byte[] Pack(string format)
    {
        byte[] font = EmbeddingTestFont.Create(Family, 1000);
        switch (format)
        {
            case "eot":
                return EotCodec.Encode(font);
            case "woff":
                return WoffCodec.Encode(font);
            case "woff2":
                return Woff2Codec.Encode(font);
            case "obfuscated":
                Assert.IsTrue(OdttfObfuscation.TryGetKey(ObfuscatedName, out Guid key));
                OdttfObfuscation.Apply(font, key);
                return font;
            default:
                return font;
        }
    }
}
