// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Fonts;

/// <summary>Tests of removing embedded fonts (T12.18.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-392")]
public sealed class RemoveEmbeddedFontTests
{
    private const string FontData = "application/x-fontdata";
    private const string Kinsoku = "<p:kinsoku lang=\"ja-JP\" invalStChars=\"!)\" invalEndChars=\"$(\"/>";
    private const string TwoFonts =
        "<p:embeddedFontLst>"
        + "<p:embeddedFont><p:font typeface=\"Lato\" panose=\"020F0502020204030204\" pitchFamily=\"34\" charset=\"-122\"/><p:regular r:id=\"rIdF1\"/><p:boldItalic r:id=\"rIdF2\"/></p:embeddedFont>"
        + "<p:embeddedFont><p:font typeface=\"Second\"/><p:bold r:id=\"rIdF3\"/></p:embeddedFont>"
        + "</p:embeddedFontLst>";

    private static readonly byte[] s_eot = Eot();
    private static readonly byte[] s_sfnt = [0, 1, 0, 0, 0, 9];
    private static readonly byte[] s_woff = [0x77, 0x4F, 0x46, 0x46, 7];

    private static byte[] Deck(bool isStrict = false, string contentType = FontData)
    {
        return Builder(isStrict, contentType).Build();
    }

    // The first font part has the content type to test, the others application/x-fontdata.
    private static OpcBuilder Builder(bool isStrict = false, string contentType = FontData)
    {
        MinimalPptxVariant variant = isStrict ? MinimalPptxVariant.Strict : MinimalPptxVariant.Transitional;
        OpcBuilder builder = MinimalPptx.CreateBuilder(variant);
        int index = builder.Parts.ToList().FindIndex(static part => part.PartName == MinimalPptx.PresentationPartName);
        OpcPart old = builder.Parts[index];
        int end = old.Xml!.LastIndexOf("</p:presentation>", StringComparison.Ordinal);
        var main = new OpcPart(
            old.PartName,
            old.ContentType,
            old.Xml[..end].Replace("<p:presentation ", "<p:presentation embedTrueTypeFonts=\"1\" saveSubsetFonts=\"1\" ", StringComparison.Ordinal) + TwoFonts + Kinsoku + old.Xml[end..]);
        foreach (OpcRelationship relationship in old.Relationships)
        {
            main.Relationships.Add(relationship);
        }

        builder.Parts[index] = main;
        byte[][] data = [s_eot, s_sfnt, s_woff];
        for (int i = 0; i < data.Length; i++)
        {
            string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            _ = builder.AddPart("/ppt/fonts/font" + number + ".fntdata", i == 0 ? contentType : FontData, data[i]);
            _ = main.AddRelationship(MinimalPptx.GetRelationshipBase(variant) + "/font", "fonts/font" + number + ".fntdata", id: "rIdF" + number);
        }

        return builder;
    }

    private static byte[] Eot()
    {
        byte[] data = new byte[40];
        data[12] = 1;
        data[34] = 0x4C;
        data[35] = 0x50;
        return data;
    }

    private static readonly string[] s_kept = ["ppt/fonts/font3.fntdata"];

    [TestMethod]
    public void RemoveEmbeddedFont_OneEntry_DropsItsPartsAndRelationships()
    {
        using Presentation presentation = Load(Deck());

        Assert.IsTrue(presentation.Fonts.RemoveEmbeddedFont("lato"));
        Assert.IsFalse(presentation.Fonts.RemoveEmbeddedFont("Lato"));
        Assert.IsFalse(presentation.Fonts.RemoveEmbeddedFont("Missing"));

        Dictionary<string, string> saved = Save(presentation);
        CollectionAssert.AreEquivalent(s_kept, saved.Keys.Where(static name => name.StartsWith("ppt/fonts/", StringComparison.Ordinal)).ToArray());
        string relationships = saved["ppt/_rels/presentation.xml.rels"];
        Assert.IsFalse(relationships.Contains("rIdF1", StringComparison.Ordinal) || relationships.Contains("rIdF2", StringComparison.Ordinal), relationships);
        StringAssert.Contains(relationships, "rIdF3");
        string main = saved["ppt/presentation.xml"];
        Assert.IsFalse(main.Contains("Lato", StringComparison.Ordinal), main);
        StringAssert.Contains(main, "Second");
    }

    [TestMethod]
    public void RemoveEmbeddedFont_LastEntry_DropsTheElement()
    {
        using Presentation presentation = Load(Deck());

        Assert.IsTrue(presentation.Fonts.RemoveEmbeddedFont("Lato"));
        Assert.IsTrue(presentation.Fonts.RemoveEmbeddedFont("Second"));

        Dictionary<string, string> saved = Save(presentation);
        Assert.IsFalse(saved.Keys.Any(static name => name.EndsWith(".fntdata", StringComparison.Ordinal)));
        Assert.IsFalse(saved["ppt/presentation.xml"].Contains("embeddedFontLst", StringComparison.Ordinal), saved["ppt/presentation.xml"]);
        Assert.IsFalse(saved["ppt/_rels/presentation.xml.rels"].Contains("rIdF", StringComparison.Ordinal));
        using var again = Presentation.Load(new MemoryStream(Bytes(presentation), writable: false));
        Assert.IsEmpty(again.Fonts.EmbeddedFonts);
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false));
    }

    private static byte[] Bytes(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Dictionary<string, string> Save(Presentation presentation)
    {
        using var zip = new ZipArchive(new MemoryStream(Bytes(presentation), writable: false), ZipArchiveMode.Read);
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            parts.Add(entry.FullName, reader.ReadToEnd());
        }

        return parts;
    }
}
