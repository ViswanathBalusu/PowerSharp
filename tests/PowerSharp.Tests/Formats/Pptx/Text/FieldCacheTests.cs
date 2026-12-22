// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Slides;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>T11.05.05: the cached text of fields at save (FR-TXT-168, spec 11 section 6.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-168")]
public sealed class FieldCacheTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    [TestMethod]
    [DataRow(FieldCacheUpdate.None, "x d u|x d u|x d u")]
    [DataRow(FieldCacheUpdate.SlideNumbers, "1 d u|2 d u|3 d u")]
    [DataRow(FieldCacheUpdate.All, "1 2/29/2024 u|2 2/29/2024 u|3 2/29/2024 u")]
    public void Save_NewDeck_WritesTheSelectedFields(FieldCacheUpdate mode, string expected)
    {
        Assert.AreEqual(expected, Caches(Save(Deck(mode))));
    }

    [TestMethod]
    [DataRow(FieldCacheUpdate.None, "3 d u|1 d u|2 d u")]
    [DataRow(FieldCacheUpdate.SlideNumbers, "1 d u|2 d u|3 d u")]
    [DataRow(FieldCacheUpdate.All, "1 2/29/2024 u|2 2/29/2024 u|3 2/29/2024 u")]
    public void Save_ReorderedDeck_RenumbersPagesThatWereNotEdited(FieldCacheUpdate mode, string expected)
    {
        using Presentation presentation = Load(Save(Deck(FieldCacheUpdate.SlideNumbers)), mode);
        presentation.Slides.Move(presentation.Slides[2], 0);
        string[] before = Texts(presentation);

        byte[] first = Save(presentation);
        byte[] second = Save(presentation);

        Assert.AreEqual(expected, Caches(first));
        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(before, Texts(presentation));
    }

    [TestMethod]
    public void Save_UneditedDeckWithOutdatedNumbers_StaysAsItIs()
    {
        byte[] source = Save(Deck(FieldCacheUpdate.None));
        using Presentation presentation = Load(source, FieldCacheUpdate.SlideNumbers);

        Assert.AreEqual("x d u|x d u|x d u", Caches(Save(presentation)));
    }

    [TestMethod]
    public void Save_FirstNumberChanged_RenumbersEverySlide()
    {
        using Presentation presentation = Load(Save(Deck(FieldCacheUpdate.SlideNumbers)), FieldCacheUpdate.SlideNumbers);
        presentation.FirstSlideNumber = 10;

        Assert.AreEqual("10 d u|11 d u|12 d u", Caches(Save(presentation)));
    }

    [TestMethod]
    public void Save_SomeSlides_CountsTheSavedOnes()
    {
        using Presentation presentation = Load(Save(Deck(FieldCacheUpdate.SlideNumbers)), FieldCacheUpdate.SlideNumbers);

        Assert.AreEqual("1 d u|2 d u", Caches(Save(presentation, [presentation.Slides[1], presentation.Slides[2]])));
    }

    [TestMethod]
    public void Save_FieldOfATableCell_IsRefreshed()
    {
        Presentation deck = Deck(FieldCacheUpdate.SlideNumbers);
        var table = new Table([new Length(100)], [new Length(50)]);
        deck.Slides[0].Shapes.Shapes.Add(table);
        TextBody cell = table[0, 0].EnsureTextBody();
        AddField(cell, FieldType.SlideNumber, "x");
        using Presentation presentation = Load(Save(deck), FieldCacheUpdate.SlideNumbers);
        presentation.Slides.Move(presentation.Slides[0], 2);

        byte[] saved = Save(presentation);

        Assert.AreEqual("1 d u|2 d u|3 d u 3", Caches(saved));
    }

    [TestMethod]
    public void Save_FieldOfALayout_KeepsItsText()
    {
        Presentation deck = SlideEditDeck.New();
        _ = SlideEditDeck.AddLayout(deck, "sldNum@12");
        _ = SlideEditDeck.AddSlides(deck, 1);

        Assert.AreEqual("old", Caches(Save(deck), "ppt/slideLayouts/"));
    }

    [TestMethod]
    public void Validate_UnknownMember_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TextOptions { FieldCache = (FieldCacheUpdate)3 }.Validate());
    }

    // Three slides, each with a slide number, a date and a field of an unknown type with the cached texts x, d and u.
    private static Presentation Deck(FieldCacheUpdate mode)
    {
        var presentation = Presentation.Create(new CreateOptions { Text = new TextOptions { FieldCache = mode } });
        foreach (Slide slide in SlideEditDeck.AddSlides(presentation, 3))
        {
            slide.Shapes.Shapes.Clear();
            var shape = new AutoShape();
            slide.Shapes.Shapes.Add(shape);
            TextBody body = TextBodyOwner.Ensure(shape);
            AddField(body, FieldType.SlideNumber, "x");
            AddField(body, FieldType.DateTimeFormat(1), "d");
            AddField(body, new FieldType("TxLink"), "u");
        }

        return presentation;
    }

    private static void AddField(TextBody body, FieldType type, string cached)
    {
        body.Paragraphs[0].AppendField(type).CachedText = cached;
    }

    private static Presentation Load(byte[] package, FieldCacheUpdate mode)
    {
        return Presentation.Load(new MemoryStream(package), new LoadOptions { Format = DocumentFormat.Pptx, Text = new TextOptions { FieldCache = mode } });
    }

    private static byte[] Save(Presentation presentation, IReadOnlyList<Slide>? slides = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new LeapDay(), Slides = slides is null ? null : [.. slides] });
        return output.ToArray();
    }

    private static string[] Texts(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<AutoShape>().SelectMany(static shape => shape.TextBody!.Paragraphs[0].Items).OfType<TextField>().Select(static field => field.CachedText)];
    }

    // The cached texts in the order of the slides of the presentation part.
    private static string Caches(byte[] package, string folder = "ppt/slides/")
    {
        XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var archive = new ZipArchive(new MemoryStream(package));
        if (folder != "ppt/slides/")
        {
            return string.Join('|', archive.Entries.Where(entry => entry.FullName.StartsWith(folder, StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(static entry => Fields(Read(entry))));
        }

        var targets = Read(archive.GetEntry("ppt/_rels/presentation.xml.rels")!).Elements().ToDictionary(static e => e.Attribute("Id")!.Value, static e => e.Attribute("Target")!.Value);
        return string.Join('|', Read(archive.GetEntry("ppt/presentation.xml")!).Descendants(p + "sldId").Select(id => Fields(Read(archive.GetEntry("ppt/" + targets[id.Attribute(r + "id")!.Value])!))));

        static string Fields(XElement part)
        {
            return string.Join(' ', part.Descendants(s_a + "fld").Select(static field => field.Element(s_a + "t")?.Value));
        }

        static XElement Read(ZipArchiveEntry entry)
        {
            using Stream stream = entry.Open();
            return XElement.Load(stream);
        }
    }

    private sealed class LeapDay : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2024, 2, 29, 12, 0, 0, TimeSpan.Zero);
        }
    }
}
