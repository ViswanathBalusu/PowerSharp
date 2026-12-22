// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of comments, authors, custom XML items and tags through a load, an edit and a save of the whole package (T21.22.04; FR-DOM-170, FR-DOM-204), and of every other setting beside the
/// slides whose part a save copies when nothing changed: an edit must reach the file. The packages are inspected with <see cref="ZipArchive"/> and LINQ to XML.
/// </summary>
[TestClass]
[Requirement("FR-DOM-170")]
[Requirement("FR-DOM-204")]
public sealed class PptxCommentsAndDataTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Ms2018 = "http://schemas.microsoft.com/office/2018/10/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string Main = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string LegacyPart = "ppt/comments/comment1.xml";
    private const string ModernPart = "ppt/comments/modernComment_100_0.xml";
    private const string ItemPart = "customXml/item1.xml";
    private const string TagsPart = "ppt/tags/tag1.xml";

    // ---- comments -----------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(CommentStorage.AsLoaded, 1, 1)]
    [DataRow(CommentStorage.Legacy, 2, 0)]
    [DataRow(CommentStorage.Modern, 0, 2)]
    public void Save_BothKindsOfComments_AreStoredAsTheOptionSays(CommentStorage storage, int legacy, int modern)
    {
        using Presentation presentation = Load(Deck());
        Assert.AreEqual("Old text|New text", string.Join('|', presentation.Slides[0].Comments.Select(static comment => comment.Text)));

        presentation.CommentStorage = storage;
        byte[] saved = Save(presentation);

        Assert.AreEqual(legacy, Count(saved, "cm", P));
        Assert.AreEqual(modern, Count(saved, "cm", P188));
        Assert.AreEqual(legacy > 0, Has(saved, "ppt/commentAuthors.xml"));
        Assert.AreEqual(modern > 0, Has(saved, "ppt/authors.xml"));
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual("New text|Old text", Sorted(again.Slides[0].Comments.Select(static comment => comment.Text)));
        Assert.AreEqual("Ada|Grace", Sorted(again.Slides[0].Comments.Select(static comment => comment.Author.Name)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_AsLoaded_KeepsTheCommentPartsByteForByte()
    {
        byte[] package = Deck();
        using Presentation presentation = Load(package);

        byte[] saved = Save(presentation);

        foreach (string part in new[] { LegacyPart, ModernPart, "ppt/commentAuthors.xml", "ppt/authors.xml", ItemPart, "customXml/itemProps1.xml", TagsPart })
        {
            CollectionAssert.AreEqual(Read(package, part), Read(saved, part), part);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_OneModernCommentEdited_LeavesTheLegacyPartAsItWas()
    {
        byte[] package = Deck();
        using Presentation presentation = Load(package);
        presentation.Slides[0].Comments.Single(static comment => comment.Storage == CommentStorage.Modern).Text = "Edited";

        byte[] saved = Save(presentation);

        CollectionAssert.AreEqual(Read(package, LegacyPart), Read(saved, LegacyPart));
        StringAssert.Contains(Encoding.UTF8.GetString(Read(saved, ModernPart)), "Edited", StringComparison.Ordinal);
        using Presentation again = Load(saved);
        Assert.AreEqual("Edited|Old text", Sorted(again.Slides[0].Comments.Select(static comment => comment.Text)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_CommentsRemovedAddedAndAuthorRenamed_AreInTheFile()
    {
        using Presentation presentation = Load(Deck());
        SlideCommentCollection comments = presentation.Slides[0].Comments;
        CommentAuthor grace = presentation.CommentAuthors.FindByName("Grace")!;
        comments.Single(static comment => comment.Storage == CommentStorage.Legacy).Remove();
        _ = comments.Single().AddReply(grace, "A reply");
        grace.Name = "Grace Hopper";

        byte[] saved = Save(presentation);

        Assert.AreEqual(0, Count(saved, "cm", P));
        using Presentation again = Load(saved);
        Comment left = again.Slides[0].Comments.Single();
        Assert.AreEqual("New text", left.Text);
        Assert.AreEqual("Grace Hopper", left.Author.Name);
        Assert.AreEqual("A reply", left.Replies.Single().Text);
    }

    // ---- custom XML and tags ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_SharedCustomXmlPartEdited_StaysOnePartForAllItsOwners()
    {
        using Presentation presentation = Load(Deck());
        CustomXmlPart item = presentation.CustomXmlParts.Single();
        Assert.AreSame(item, presentation.CustomData.Parts.Single());
        Assert.AreSame(item, presentation.Slides[0].CustomData.Parts.Single());

        item.SetXml("<data xmlns=\"http://example.com/data\">2</data>");
        byte[] saved = Save(presentation);

        Assert.AreEqual("2", XDocument.Load(new MemoryStream(Read(saved, ItemPart))).Root!.Value);
        Assert.AreEqual(1, Names(saved).Count(static name => name.StartsWith("customXml/item", StringComparison.Ordinal) && !name.Contains("Props", StringComparison.Ordinal)));
        using Presentation again = Load(saved);
        Assert.AreSame(again.CustomXmlParts.Single(), again.CustomData.Parts.Single());
        Assert.AreSame(again.CustomXmlParts.Single(), again.Slides[0].CustomData.Parts.Single());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_SharedCustomXmlPart_GoesWithTheItemAndNotWithOneReference()
    {
        using Presentation presentation = Load(Deck());
        CustomXmlPart item = presentation.CustomXmlParts.Single();

        Assert.IsTrue(presentation.Slides[0].CustomData.RemovePart(item));
        byte[] one = Save(presentation);
        using (Presentation again = Load(one))
        {
            Assert.AreEqual(1, again.CustomXmlParts.Count);
            Assert.AreEqual(1, again.CustomData.Parts.Count);
            Assert.AreEqual(0, again.Slides[0].CustomData.Parts.Count);
        }

        item.Remove();
        byte[] none = Save(presentation);
        Assert.IsFalse(Names(none).Any(static name => name.StartsWith("customXml/", StringComparison.Ordinal)));
        using Presentation last = Load(none);
        Assert.AreEqual(0, last.LoadReport.Repairs.Count);
        Assert.AreEqual(0, last.CustomXmlParts.Count + last.CustomData.Parts.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_CustomXmlPartAdded_IsInTheFileWithItsReferences()
    {
        using Presentation presentation = Load(Deck());
        var id = new Guid("5D3C9F0E-52A7-4C5B-9D1C-3C1B7E0F1A2B");
        presentation.Slides[0].CustomData.AddPart(presentation.CustomXmlParts.Add(id, "<more/>"));

        using Presentation again = Load(Save(presentation));

        Assert.AreEqual(2, again.CustomXmlParts.Count);
        Assert.AreEqual("<more/>", again.CustomXmlParts.FindByItemId(id)!.GetXml());
        Assert.AreEqual(2, again.Slides[0].CustomData.Parts.Count);
    }

    // ---- edits beside the slides --------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Every edit of a setting that has a part of its own, or a part that a save copies unless it changed: with the part in the file and without it.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(EditNames))]
    public void Save_SettingEdited_IsReadBack(string name, bool withSettingsParts)
    {
        (Action<Presentation> edit, Func<Presentation, object?> read) = s_edits[name];
        using Presentation presentation = Load(Deck(withSettingsParts));
        object? before = read(presentation);
        edit(presentation);
        object? expected = read(presentation);
        Assert.IsFalse(Equals(before, expected), "The edit changes nothing, so the test proves nothing.");

        using Presentation again = Load(Save(presentation));

        Assert.AreEqual(expected, read(again));
        Assert.IsTrue(again.LoadReport.Repairs.Count <= presentation.LoadReport.Repairs.Count, "The save caused a repair.");
    }

    private static readonly Dictionary<string, (Action<Presentation> Edit, Func<Presentation, object?> Read)> s_edits = new()
    {
        ["show.loop"] = (static p => p.SlideShow.Loop = true, static p => p.SlideShow.Loop),
        ["show.mode"] = (static p => p.SlideShow.Mode = SlideShowMode.Kiosk, static p => p.SlideShow.Mode),
        ["print.what"] = (static p => p.Print.What = PrintWhat.Handouts3, static p => p.Print.What),
        ["images"] = (static p => p.ImageSettings = new ImageSettings { DiscardEditingData = true }, static p => p.ImageSettings.DiscardEditingData),
        ["view.last"] = (static p => p.ViewProperties.LastView = ViewType.SlideSorter, static p => p.ViewProperties.LastView),
        ["view.comments"] = (static p => p.ViewProperties.ShowComments = false, static p => p.ViewProperties.ShowComments),
        ["view.grid"] = (static p => p.ViewProperties.GridSpacing = new Size2D(new Length(100_000), new Length(100_000)), static p => p.ViewProperties.GridSpacing),
        ["firstNumber"] = (static p => p.FirstSlideNumber = 7, static p => p.FirstSlideNumber),
        ["notesSize"] = (static p => p.NotesSize = new Size2D(new Length(5_000_000), new Length(6_000_000)), static p => p.NotesSize),
        ["settings"] = (static p => p.Settings.RightToLeft = true, static p => p.Settings.RightToLeft),
        ["photoAlbum"] = (static p => p.PhotoAlbum = new PhotoAlbumSettings { BlackAndWhite = true }, static p => p.PhotoAlbum?.BlackAndWhite),
        ["kinsoku"] = (static p => p.Kinsoku = new KinsokuSettings { Language = "ja-JP", InvalidLineStartChars = "!", InvalidLineEndChars = "$" }, static p => p.Kinsoku?.InvalidLineStartChars),
        ["section"] = (static p => p.Sections.Add("Part one", p.Slides[0]), static p => string.Join('|', p.Sections.Select(static s => s.Name))),
        ["customShow"] = (static p => p.CustomShows.Add("Short", [p.Slides[0]]), static p => string.Join('|', p.CustomShows.Select(static s => s.Name))),
        ["core"] = (static p => p.Properties.Core.Title = "A title", static p => p.Properties.Core.Title),
        ["theme"] = (static p => p.Masters[0].Theme.Name = "Another", static p => p.Masters[0].Theme.Name),
        ["slide.name"] = (static p => p.Slides[0].Name = "First", static p => p.Slides[0].Name),
        ["slide.hidden"] = (static p => p.Slides[0].Hidden = true, static p => p.Slides[0].Hidden),
        ["layout.name"] = (static p => p.Masters[0].Layouts[0].Name = "Plain", static p => p.Masters[0].Layouts[0].Name),
        ["master.preserve"] = (static p => p.Masters[0].Preserve = true, static p => p.Masters[0].Preserve),
        ["background"] = (static p => p.Slides[0].Background.Properties = new BackgroundProperties(new SolidFill(ColorSpec.FromHex("112233"))), static p => p.Slides[0].Background.Properties?.Fill),
        ["company"] = (static p => p.Properties.Extended.Company = "A company", static p => p.Properties.Extended.Company),
        ["tags.slide.value"] = (static p => SetTag(p.Slides[0].CustomData.Tags, "KEY"), static p => Tags(p.Slides[0].CustomData.Tags)),
        ["tags.slide.new"] = (static p => p.Slides[0].CustomData.Tags.Add("OTHER", "2"), static p => Tags(p.Slides[0].CustomData.Tags)),
        ["tags.slide.none"] = (static p => p.Slides[0].CustomData.Tags.Clear(), static p => Tags(p.Slides[0].CustomData.Tags)),
        ["tags.presentation"] = (static p => p.CustomData.Tags.Add("DECK", "3"), static p => Tags(p.CustomData.Tags)),
        ["tags.master"] = (static p => p.Masters[0].CustomData.Tags.Add("MASTER", "4"), static p => Tags(p.Masters[0].CustomData.Tags)),
        ["item.schemas"] = (static p => p.CustomXmlParts[0].SetSchemaReferences(["http://example.com/other"]), static p => string.Join('|', p.CustomXmlParts[0].SchemaReferences)),
        ["label"] = (
            static p => p.Security.SensitivityLabels.Set(new Guid("11111111-2222-3333-4444-555555555555"), new Guid("66666666-7777-8888-9999-AAAAAAAAAAAA"), LabelAssignmentMethod.Privileged),
            static p => p.Security.SensitivityLabels.Count),
    };

    public static IEnumerable<object[]> EditNames =>
        s_edits.Keys.Order(StringComparer.Ordinal).SelectMany(static name => new object[][] { [name, true], [name, false] });

    private static void SetTag(TagCollection tags, string name)
    {
        _ = tags.Remove(name);
        tags.Add(name, "changed");
    }

    private static string Tags(TagCollection tags)
    {
        return string.Join('|', tags.Select(static tag => tag.Name + "=" + tag.Value));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------

    // One slide with a legacy and a modern comment, tags, and a custom XML item that the presentation and the slide refer to.
    private static byte[] Deck(bool withSettingsParts = true)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = Replace(builder, MinimalPptx.SlidePartName, "</p:spTree>", "</p:spTree><p:custDataLst><p:custData r:id=\"rId83\"/><p:tags r:id=\"rId84\"/></p:custDataLst>");
        _ = slide.AddRelationship(Odr + "comments", "../comments/comment1.xml", id: "rId81");
        _ = slide.AddRelationship(Ms2018 + "comments", "../comments/modernComment_100_0.xml", id: "rId82");
        _ = slide.AddRelationship(Odr + "customXml", "../../customXml/item1.xml", id: "rId83");
        _ = slide.AddRelationship(Odr + "tags", "../tags/tag1.xml", id: "rId84");
        string presentationXml = builder.Parts.Single(static part => part.PartName == MinimalPptx.PresentationPartName).Xml!;
        string notesSize = presentationXml[presentationXml.IndexOf("<p:notesSz", StringComparison.Ordinal)..];
        notesSize = notesSize[..(notesSize.IndexOf("/>", StringComparison.Ordinal) + 2)];
        OpcPart main = Replace(builder, MinimalPptx.PresentationPartName, notesSize, notesSize + "<p:custDataLst><p:custData r:id=\"rId93\"/></p:custDataLst>");
        _ = main.AddRelationship(Odr + "commentAuthors", "commentAuthors.xml", id: "rId91");
        _ = main.AddRelationship(Ms2018 + "authors", "authors.xml", id: "rId92");
        _ = main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId93");
        if (!withSettingsParts)
        {
            foreach (string name in new[] { MinimalPptx.PresentationPropertiesPartName, MinimalPptx.ViewPropertiesPartName, MinimalPptx.TableStylesPartName })
            {
                _ = builder.Parts.Remove(builder.Parts.Single(part => part.PartName == name));
                _ = main.Relationships.Remove(main.Relationships.Single(relationship => name.EndsWith("/" + relationship.Target, StringComparison.Ordinal)));
            }
        }

        _ = builder.AddPart("/ppt/commentAuthors.xml", Pml + "commentAuthors+xml", $"<p:cmAuthorLst xmlns:p=\"{P}\"><p:cmAuthor id=\"0\" name=\"Ada\" initials=\"A\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>");
        _ = builder.AddPart("/" + LegacyPart, Pml + "comments+xml", $"<p:cmLst xmlns:p=\"{P}\"><p:cm authorId=\"0\" dt=\"2024-01-02T03:04:05\" idx=\"1\"><p:pos x=\"10\" y=\"20\"/><p:text>Old text</p:text></p:cm></p:cmLst>");
        _ = builder.AddPart(
            "/ppt/authors.xml",
            "application/vnd.ms-powerpoint.authors+xml",
            $"<p188:authorLst xmlns:p188=\"{P188}\"><p188:author id=\"{{A0000000-0000-0000-0000-000000000001}}\" name=\"Grace\" initials=\"G\" userId=\"grace\" providerId=\"None\"/></p188:authorLst>");
        _ = builder.AddPart(
            "/" + ModernPart,
            "application/vnd.ms-powerpoint.comments+xml",
            $"<p188:cmLst xmlns:p188=\"{P188}\" xmlns:a=\"{Main}\" xmlns:pc=\"http://schemas.microsoft.com/office/powerpoint/2013/main/command\"><p188:cm id=\"{{B0000000-0000-0000-0000-000000000001}}\""
            + " authorId=\"{A0000000-0000-0000-0000-000000000001}\" created=\"2026-03-04T05:06:07.123Z\"><pc:sldMkLst><pc:docMk/><pc:sldMk cId=\"0\" sldId=\"256\"/></pc:sldMkLst>"
            + "<p188:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>New text</a:t></a:r></a:p></p188:txBody></p188:cm></p188:cmLst>");
        _ = builder.AddPart("/" + TagsPart, Pml + "tags+xml", $"<p:tagLst xmlns:p=\"{P}\"><p:tag name=\"KEY\" val=\"1\"/></p:tagLst>");
        var item = new OpcPart("/" + ItemPart, "application/xml", "<data xmlns=\"http://example.com/data\">1</data>");
        _ = item.AddRelationship(Odr + "customXmlProps", "itemProps1.xml", id: "rId1");
        _ = builder.AddPart(item);
        _ = builder.AddPart(
            "/customXml/itemProps1.xml",
            "application/vnd.openxmlformats-officedocument.customXmlProperties+xml",
            "<ds:datastoreItem ds:itemID=\"{C0000000-0000-0000-0000-000000000001}\" xmlns:ds=\"http://schemas.openxmlformats.org/officeDocument/2006/customXml\"><ds:schemaRefs/></ds:datastoreItem>");
        return builder.Build();
    }

    private static OpcPart Replace(OpcBuilder builder, string name, string old, string replacement)
    {
        OpcPart part = builder.Parts.Single(candidate => candidate.PartName == name);
        string xml = part.Xml!;
        Assert.IsTrue(xml.Contains(old, StringComparison.Ordinal), $"{name} has no {old}.");
        var changed = new OpcPart(name, part.ContentType, xml.Replace(old, replacement, StringComparison.Ordinal));
        foreach (OpcRelationship relationship in part.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        builder.Parts[builder.Parts.IndexOf(part)] = changed;
        return changed;
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static string Sorted(IEnumerable<string> values)
    {
        return string.Join('|', values.Order(StringComparer.Ordinal));
    }

    private static string[] Names(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName)];
    }

    private static bool Has(byte[] package, string name)
    {
        return Names(package).Contains(name);
    }

    private static byte[] Read(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The comments of all comment parts with a namespace.
    private static int Count(byte[] package, string element, string namespaceUri)
    {
        return Names(package)
            .Where(static name => name.StartsWith("ppt/comments/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal))
            .Sum(name => XDocument.Load(new MemoryStream(Read(package, name))).Root!.Elements(XName.Get(element, namespaceUri)).Count());
    }
}
