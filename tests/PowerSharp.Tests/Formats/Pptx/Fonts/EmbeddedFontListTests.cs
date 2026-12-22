// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Fonts;

/// <summary>T12.18.02: the embedded font list and the kinsoku characters of the presentation part (spec 12 section 5.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddedFontListTests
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

    private RecordingDiagnosticsSink _sink = new();

    [TestMethod]
    [Requirement("SR-LYT-001")]
    [Requirement("SR-LYT-002")]
    [Requirement("SR-LYT-003")]
    [Requirement("SR-LYT-009")]
    [Requirement("SR-LYT-010")]
    [DataRow(false)]
    [DataRow(true)]
    public void Load_List_GivesTheEntriesInOrder(bool isStrict)
    {
        using Presentation presentation = Load(Deck(isStrict));

        Assert.IsTrue(presentation.Fonts.EmbedTrueTypeFonts);
        Assert.AreEqual(FontEmbeddingScope.UsedCharacters, presentation.Fonts.EmbedScope);
        Assert.HasCount(2, presentation.Fonts.EmbeddedFonts);
        EmbeddedFont lato = presentation.Fonts.EmbeddedFonts[0];
        Assert.AreEqual(new TextFont("Lato", "020F0502020204030204", 34, 134), lato.Font);
        CollectionAssert.AreEqual(s_eot, Bytes(lato.Regular));
        CollectionAssert.AreEqual(s_sfnt, Bytes(lato.BoldItalic));
        Assert.IsNull(lato.Bold);
        Assert.IsNull(lato.Italic);
        Assert.AreEqual(EmbeddedFontFormat.Eot, lato.Format);
        Assert.IsTrue(lato.IsSubset);
        EmbeddedFont second = presentation.Fonts.EmbeddedFonts[1];
        Assert.AreEqual(new TextFont("Second"), second.Font);
        CollectionAssert.AreEqual(s_woff, Bytes(second.Bold));
        Assert.IsNull(second.Regular);
        KinsokuSettings kinsoku = presentation.TextSettings.Kinsoku!;
        Assert.AreEqual(("ja-JP", "!)", "$("), (kinsoku.Language, kinsoku.InvalidLineStartChars, kinsoku.InvalidLineEndChars));
        Assert.IsEmpty(Missing());
    }

    [TestMethod]
    [Requirement("SR-LYT-004")]
    [DataRow("application/x-fontdata", true)]
    [DataRow("application/x-font-ttf", true)]
    [DataRow("application/x-font-otf", true)]
    [DataRow("font/ttf", true)]
    [DataRow("font/otf", true)]
    [DataRow("font/sfnt", true)]
    [DataRow("application/vnd.openxmlformats-officedocument.obfuscatedFont", true)]
    [DataRow("application/octet-stream", false)]
    public void Load_ContentType_DecidesWhetherTheDataIsUsed(string contentType, bool isUsed)
    {
        using Presentation presentation = Load(Deck(contentType: contentType));

        EmbeddedFont lato = presentation.Fonts.EmbeddedFonts[0];
        Assert.AreEqual(isUsed, lato.Regular is not null);
        Assert.AreEqual(isUsed ? 0 : 1, Missing().Length);
        Assert.AreEqual(contentType.EndsWith("obfuscatedFont", StringComparison.Ordinal), lato.Format == EmbeddedFontFormat.Obfuscated);
    }

    [TestMethod]
    [Requirement("SR-LYT-007")]
    public void Save_UneditedDeck_IsByteForByteTheSame()
    {
        byte[] source = Deck();
        using Presentation presentation = Load(source);

        AssertSameParts(source, Save(presentation));
    }

    [TestMethod]
    [Requirement("SR-LYT-007")]
    [Requirement("SR-LYT-012")]
    public void Save_RewrittenPresentationPart_KeepsTheListAndTheFontParts()
    {
        using Presentation presentation = Load(Deck());
        presentation.FirstSlideNumber = 5;

        byte[] saved = Save(presentation);

        AssertFonts(saved);
        XElement[] children = [.. MainXml(saved).Elements()];
        int fonts = Array.FindIndex(children, static e => e.Name.LocalName == "embeddedFontLst");
        Assert.AreEqual("notesSz", children[fonts - 1].Name.LocalName);
        Assert.AreEqual("kinsoku", children[fonts + 1].Name.LocalName);
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse(Declared(TwoFonts)).Elements().Single(), Clean(children[fonts])), children[fonts].ToString());
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse(Declared(Kinsoku)).Elements().Single(), Clean(children[fonts + 1])));
    }

    [TestMethod]
    [Requirement("SR-LYT-011")]
    [DataRow(true, DisplayName = "no relationship")]
    [DataRow(false, DisplayName = "no part")]
    public void Load_EntryWithoutItsPart_IsKeptAndReported(bool omitRelationship)
    {
        OpcBuilder builder = Builder();
        if (omitRelationship)
        {
            OpcPart main = builder.Parts.Single(static part => part.PartName == MinimalPptx.PresentationPartName);
            _ = main.Relationships.Remove(main.Relationships.Single(static relationship => relationship.Id == "rIdF3"));
        }
        else
        {
            builder.Parts.Single(static part => part.PartName == "/ppt/fonts/font3.fntdata").OmitPartItem = true;
        }

        using Presentation presentation = Load(builder.Build());
        Assert.HasCount(1, Missing());
        Assert.AreEqual("Second", presentation.Fonts.EmbeddedFonts[1].Typeface);
        Assert.IsNull(presentation.Fonts.EmbeddedFonts[1].Bold);

        presentation.FirstSlideNumber = 5;
        XElement[] entries = [.. MainXml(Save(presentation)).Descendants().Where(static e => e.Name.LocalName == "embeddedFont")];
        Assert.HasCount(2, entries);
        Assert.AreEqual("rIdF3", entries[1].Elements().Last().Attributes().Single(static a => a.Name.LocalName == "id").Value);
    }

    [TestMethod]
    [Requirement("SR-LYT-001")]
    [Requirement("SR-LYT-003")]
    [Requirement("SR-LYT-016")]
    public void Save_ChangedList_IsWrittenFromTheModel()
    {
        using Presentation presentation = Load(Deck());
        presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont("Third", null, 200, 1), null, italic: new TestBlob(s_eot)));

        byte[] saved = Save(presentation);

        CollectionAssert.AreEqual(saved, Save(presentation));
        AssertFonts(saved);
        CollectionAssert.AreEqual(s_eot, Parts(saved)["ppt/fonts/font4.fntdata"]);
        XElement font = MainXml(saved).Descendants().Last(static e => e.Name.LocalName == "font");
        Assert.AreEqual("typeface=Third pitchFamily=-56 charset=1", string.Join(' ', font.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value)));
        using Presentation again = Load(saved);
        Assert.AreEqual("Lato Second Third", string.Join(' ', again.Fonts.EmbeddedFonts.Select(static entry => entry.Typeface)));
        CollectionAssert.AreEqual(s_eot, Bytes(again.Fonts.EmbeddedFonts[2].Italic));
        Assert.AreEqual((byte)200, again.Fonts.EmbeddedFonts[2].PitchFamily);
        Assert.IsEmpty(Missing());
    }

    [TestMethod]
    [Requirement("SR-LYT-006")]
    public void Save_NewPresentationWithAFont_NamesThePartsFromOne()
    {
        using var presentation = Presentation.Create();
        presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont("New"), new TestBlob(s_eot), new TestBlob(s_sfnt)));

        byte[] saved = Save(presentation);

        CollectionAssert.AreEqual(s_eot, Parts(saved)["ppt/fonts/font1.fntdata"]);
        CollectionAssert.AreEqual(s_sfnt, Parts(saved)["ppt/fonts/font2.fntdata"]);
        Assert.Contains(FontData, Encoding.UTF8.GetString(Parts(saved)["[Content_Types].xml"]));
    }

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

    private Presentation Load(byte[] package)
    {
        _sink = new RecordingDiagnosticsSink();
        return Presentation.Load(new MemoryStream(package), new LoadOptions { Format = DocumentFormat.Pptx, Diagnostics = new DiagnosticsOptions { Sink = _sink } });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // The reports of the last load.
    private string[] Missing()
    {
        return [.. _sink.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == "PS1206").Select(static diagnostic => diagnostic.Message)];
    }

    private static byte[] Bytes(IBlobSource? source)
    {
        using Stream stream = source!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static Dictionary<string, byte[]> Parts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        return archive.Entries.ToDictionary(static entry => entry.FullName, static entry =>
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
    }

    private static XElement MainXml(byte[] package)
    {
        return XElement.Load(new MemoryStream(Parts(package)["ppt/presentation.xml"]));
    }

    private static void AssertFonts(byte[] package)
    {
        Dictionary<string, byte[]> parts = Parts(package);
        CollectionAssert.AreEqual(s_eot, parts["ppt/fonts/font1.fntdata"]);
        CollectionAssert.AreEqual(s_sfnt, parts["ppt/fonts/font2.fntdata"]);
        CollectionAssert.AreEqual(s_woff, parts["ppt/fonts/font3.fntdata"]);
    }

    private static void AssertSameParts(byte[] expected, byte[] actual)
    {
        Dictionary<string, byte[]> left = Parts(expected);
        Dictionary<string, byte[]> right = Parts(actual);
        CollectionAssert.AreEquivalent(left.Keys, right.Keys);
        foreach ((string name, byte[] content) in left)
        {
            CollectionAssert.AreEqual(content, right[name], name);
        }
    }

    private static string Declared(string xml)
    {
        return "<w xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" + xml + "</w>";
    }

    // Without the declarations that the element repeats.
    private static XElement Clean(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy;
    }

    private sealed class TestBlob(byte[] data) : IBlobSource
    {
        public long Length => data.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(data, writable: false);
        }
    }
}
