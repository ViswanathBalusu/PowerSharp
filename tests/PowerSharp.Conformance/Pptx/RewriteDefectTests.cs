// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// What a save that writes every part again once changed in decks that it had not edited (T21.16.02, TR-PPTX-002): the thumbnail relationship of a Strict package,
/// the guides of the view properties and the absent choices of the slide show. Each deck is made here, so the tests run without the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-002")]
public sealed class RewriteDefectTests
{
    private const string Opc = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";
    private const string Misplaced = "http://purl.oclc.org/ooxml/officeDocument/relationships/metadata/thumbnail";

    [TestMethod]
    public void StrictDeckWithTheThumbnailTypeOfPowerPoint_KeepsItInStrictAndNotInTransitional()
    {
        byte[] strict = Save(Deck(), new PptxSaveOptions { Conformance = OoxmlConformance.Strict });
        strict = Change(strict, "_rels/.rels", static text =>
        {
            const string Relationship = "<Relationship Id=\"rId99\" Type=\"" + Misplaced + "\" Target=\"docProps/thumbnail.jpeg\"/></Relationships>";
            return text.Replace("</Relationships>", Relationship, StringComparison.Ordinal);
        });
        strict = Change(strict, "[Content_Types].xml", static text => text.Replace("</Types>", "<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/></Types>", StringComparison.Ordinal));
        strict = Add(strict, "docProps/thumbnail.jpeg", [0xFF, 0xD8, 0xFF, 0xD9]);

        string kept = Read(Save(strict, new PptxSaveOptions { ForceRewrite = true }), "_rels/.rels");
        string transitional = Read(Save(strict, new PptxSaveOptions { ForceRewrite = true, Conformance = OoxmlConformance.Transitional }), "_rels/.rels");

        StringAssert.Contains(kept, "Type=\"" + Misplaced + "\"");
        StringAssert.Contains(transitional, "Type=\"" + Opc + "\"");
    }

    [TestMethod]
    public void GuidesOfTheViewPropertiesThatAListOfThePresentationOutranks_AreWrittenBack()
    {
        const string List = "<p:extLst><p:ext uri=\"{EFAFB233-063F-42B5-8137-9DF3F51BA10A}\"><p15:sldGuideLst xmlns:p15=\"http://schemas.microsoft.com/office/powerpoint/2012/main\">"
            + "<p15:guide id=\"1\" orient=\"horz\" pos=\"800\"/></p15:sldGuideLst></p:ext></p:extLst></p:presentation>";
        const string Guides = "<p:guideLst><p:guide orient=\"horz\" pos=\"800\"/><p:guide pos=\"3840\"/></p:guideLst></p:cSldViewPr>";
        byte[] deck = Save(Deck(), new PptxSaveOptions());
        deck = Change(deck, "ppt/presentation.xml", static text => text.Replace("</p:presentation>", List, StringComparison.Ordinal));
        deck = Change(deck, "ppt/viewProps.xml", static _ => "<p:viewPr xmlns:p=\"" + RepairDeck.P + "\"><p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale><a:sx xmlns:a=\"" + RepairDeck.A
            + "\" n=\"1\" d=\"1\"/><a:sy xmlns:a=\"" + RepairDeck.A + "\" n=\"1\" d=\"1\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr>" + Guides + "</p:slideViewPr></p:viewPr>");

        StringAssert.Contains(Read(deck, "ppt/viewProps.xml"), Guides);

        string written = Read(Save(deck, new PptxSaveOptions { ForceRewrite = true }), "ppt/viewProps.xml");

        StringAssert.Contains(written.Replace(" />", "/>", StringComparison.Ordinal), Guides);
    }

    [TestMethod]
    public void ShowWithoutModeAndRange_GetsNone()
    {
        byte[] deck = Save(Deck(), new PptxSaveOptions());
        deck = Change(deck, "ppt/presProps.xml", static text => System.Text.RegularExpressions.Regex.Replace(
            text,
            "<p:presentationPr([^>]*?)(/>|>.*</p:presentationPr>)",
            "<p:presentationPr$1><p:showPr showNarration=\"1\"/></p:presentationPr>",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(5)));

        string written = Read(Save(deck, new PptxSaveOptions { ForceRewrite = true }), "ppt/presProps.xml");

        StringAssert.Contains(written, "showNarration=\"1\"");
        Assert.IsFalse(written.Contains("present/", StringComparison.Ordinal) || written.Contains("sldAll", StringComparison.Ordinal), written);
    }

    private static byte[] Deck()
    {
        return new RepairDeck().Build().Build();
    }

    private static byte[] Save(byte[] input, PptxSaveOptions options)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx, new SaveOptions { Pptx = options });
        return saved.ToArray();
    }

    private static string Read(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    private static byte[] Change(byte[] package, string name, Func<string, string> change)
    {
        string text = Read(package, name);
        string changed = change(text);
        Assert.AreNotEqual(text, changed, name);
        return Add(package, name, Encoding.UTF8.GetBytes(changed));
    }

    // Adds or replaces an entry.
    private static byte[] Add(byte[] package, string name, byte[] content)
    {
        using var buffer = new MemoryStream();
        buffer.Write(package);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(name)?.Delete();
            using Stream target = zip.CreateEntry(name).Open();
            target.Write(content);
        }

        return buffer.ToArray();
    }
}
