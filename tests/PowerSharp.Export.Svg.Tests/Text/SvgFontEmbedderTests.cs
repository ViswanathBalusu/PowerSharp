// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// Tests of the font files (T29.08.03, FR-SVG-064 to FR-SVG-066): the files are decoded and read back as fonts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgFontEmbedderTests
{
    private static SvgFontFace Use(SvgFontFaces faces, FontFace face, params string[] texts)
    {
        SvgFontFace font = faces.Use(face).Font!;
        faces.Add(font, [.. texts.Select(static t => new SvgTextSegment(t, [.. t.Select(static (_, i) => (float)i)], null))]);
        return font;
    }

    private static string Style(SvgFontFaces faces, SvgResourceWriter? resources = null)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("defs");
            faces.WriteStyle(writer, SvgProfile.Svg2, resources);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    [TestMethod]
    [Requirement("FR-SVG-064")]
    [Requirement("FR-SVG-065")]
    public void Woff2_HoldsASubsetWithEveryCharacterOfTheText()
    {
        FontFace face = SvgTextScene.Face();
        var faces = new SvgFontFaces(string.Empty, SvgFontMode.EmbedWoff2);
        _ = Use(faces, face, "AB", "A F");

        string style = Style(faces);

        string data = Regex.Match(style, "data:font/woff2;base64,([^)]*)\\) format\\(\"woff2\"\\)", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        FontFace subset = FontFace.Load(Woff2Codec.Decode(Convert.FromBase64String(data))).Single();
        foreach (char c in "AB F")
        {
            Assert.IsTrue(subset.TryGetGlyph(c, out ushort glyph) && glyph != 0, c.ToString());
            _ = face.TryGetGlyph(c, out ushort original);
            Assert.AreEqual(face.GetGlyphMetrics(original).Advance, subset.GetGlyphMetrics(glyph).Advance);
        }

        Assert.IsFalse(subset.TryGetGlyph('D', out _));
    }

    [TestMethod]
    [Requirement("FR-SVG-064")]
    public void Woff_IsDecodedToAFontToo()
    {
        var faces = new SvgFontFaces(string.Empty, SvgFontMode.EmbedWoff);
        _ = Use(faces, SvgTextScene.Face(), "A");

        string style = Style(faces);

        string data = Regex.Match(style, "data:font/woff;base64,([^)]*)\\) format\\(\"woff\"\\)", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        Assert.IsTrue(FontFace.Load(WoffCodec.Decode(Convert.FromBase64String(data))).Single().TryGetGlyph('A', out _));
    }

    [TestMethod]
    [Requirement("FR-SVG-066")]
    [DataRow(0x0000, true)]
    [DataRow(0x0002, false)]
    [DataRow(0x0004, true)]
    [DataRow(0x0008, true)]
    [DataRow(0x0200, false)]
    [DataRow(0x0104, true)]
    public void TheLicenseBits_DecideWhetherAFontMayBeCopied(int fsType, bool expected)
    {
        FontFace face = SvgTextScene.Face(fsType);

        Assert.AreEqual(expected, SvgFontEmbedder.MayEmbed(face));
        Assert.AreEqual(expected, new SvgFontFaces(string.Empty, SvgFontMode.Link).Use(face).Font is not null);
    }

    [TestMethod]
    [Requirement("FR-SVG-066")]
    public void AFontThatMayNotBeSubset_IsEmbeddedInFull()
    {
        var faces = new SvgFontFaces(string.Empty, SvgFontMode.EmbedWoff2);
        SvgFontFace font = Use(faces, SvgTextScene.Face(fsType: 0x0100), "A");

        FontFace whole = FontFace.Load(Woff2Codec.Decode(SvgFontEmbedder.Build(font, woff2: true))).Single();

        Assert.IsTrue(whole.TryGetGlyph('D', out _));
        Assert.AreEqual(SvgTextScene.Face().GlyphCount, whole.GlyphCount);
    }

    [TestMethod]
    [Requirement("FR-SVG-065")]
    public void AClusterOfSeveralCharacters_KeepsTheLayoutTables_AndAddsTheComposedLetter()
    {
        var faces = new SvgFontFaces(string.Empty, SvgFontMode.EmbedWoff2);
        SvgFontFace font = Use(faces, SvgTextScene.Face(), "A");
        Assert.IsFalse(font.NeedsLayout);

        faces.Add(font, [new SvgTextSegment("A\u0301", [1f], null)]);

        Assert.IsTrue(font.NeedsLayout);
        Assert.AreEqual("65 193 769", string.Join(' ', font.CodePoints.Order()));
    }

    [TestMethod]
    [Requirement("FR-SVG-064")]
    public void LinkedFonts_AreOneFileForTheDeck_WithTheCharactersOfEveryPage()
    {
        var output = new MemoryExportOutput();
        var resources = new SvgResourceWriter(output, shared: true);
        var faces = new SvgFontFaces("p", SvgFontMode.Link, shared: true);
        FontFace face = SvgTextScene.Face();

        faces.BeginPage();
        SvgFontFace font = Use(faces, face, "A");
        string first = Style(faces, resources);
        faces.BeginPage();
        _ = Use(faces, face, "B");
        string second = Style(faces, resources);
        Assert.IsEmpty(output.Files);
        faces.WriteSharedFiles(resources);

        Assert.AreEqual(first, second);
        Assert.MatchesRegex("^pft[0-9a-f]{8}$", font.Family);
        Assert.Contains("url(\"fonts/" + font.Family + ".woff2\") format(\"woff2\")", first);
        FontFace linked = FontFace.Load(Woff2Codec.Decode(output.Files["fonts/" + font.Family + ".woff2"].Span)).Single();
        Assert.IsTrue(linked.TryGetGlyph('A', out _) && linked.TryGetGlyph('B', out _));
    }

    [TestMethod]
    [Requirement("FR-SVG-064")]
    public void AUrlFromTheCallback_CannotLeaveTheRule()
    {
        var output = new MemoryExportOutput();
        var faces = new SvgFontFaces(string.Empty, SvgFontMode.Link);
        _ = Use(faces, SvgTextScene.Face(), "A");

        string style = Style(faces, new SvgResourceWriter(output, static _ => "x\")}</style>"));

        Assert.Contains("url(\"x\\22 )}\\3c /style\\3e \")", style);
    }

    [TestMethod]
    public void TheSameText_GivesTheSameBytes()
    {
        byte[][] files = [.. Enumerable.Range(0, 2).Select(static _ => SvgFontEmbedder.Build(Use(new SvgFontFaces(string.Empty, SvgFontMode.EmbedWoff2), SvgTextScene.Face(), "AB"), woff2: true))];

        CollectionAssert.AreEqual(files[0], files[1]);
        Assert.AreEqual("wOF2", Encoding.ASCII.GetString(files[0], 0, 4));
    }

    [TestMethod]
    [Requirement("NFR-SVG-001")]
    [Requirement("NFR-SVG-007")]
    public void SameCharacters_TakeTheFileThatWasMade_WithTheBytesOfANewOne_AndTheCacheIsBounded()
    {
        FontFace face = SvgTextScene.Face();
        var font = new SvgFontFace(face, ((PowerSharp.Graphics.Text.IFontFaceRef)face).Identity, "f");
        font.Add(new SvgTextSegment("AB", [0f, 1f], null));
        var again = new SvgFontFace(face, ((PowerSharp.Graphics.Text.IFontFaceRef)face).Identity, "g");
        again.Add(new SvgTextSegment("BA", [0f, 1f], null));

        byte[] file = SvgFontEmbedder.Build(font, woff2: true);
        Assert.AreSame(file, SvgFontEmbedder.Build(again, woff2: true), "The same characters in another export.");
        CollectionAssert.AreEqual(SvgFontEmbedder.BuildNew(font, woff2: true, null), file);
        CollectionAssert.AreNotEqual(file, SvgFontEmbedder.Build(font, woff2: false), "The format takes part in the key.");

        again.Add(new SvgTextSegment("D", [0f], null));
        CollectionAssert.AreNotEqual(file, SvgFontEmbedder.Build(again, woff2: true), "The characters take part in the key.");

        _ = Parallel.For(0, 3 * SvgSubsetCache.MaxEntries, i =>
        {
            var other = new SvgFontFace(face, ((PowerSharp.Graphics.Text.IFontFaceRef)face).Identity, "h");
            string text = string.Concat("ABDFabdf".Where((_, bit) => ((i + 1) & (1 << bit)) != 0));
            other.Add(new SvgTextSegment(text, [.. text.Select(static (_, x) => (float)x)], null));
            CollectionAssert.AreEqual(SvgFontEmbedder.BuildNew(other, woff2: false, null), SvgFontEmbedder.Build(other, woff2: false));
        });
        Assert.IsLessThanOrEqualTo(SvgSubsetCache.MaxEntries, SvgSubsetCache.For(face).Count);
    }
}
