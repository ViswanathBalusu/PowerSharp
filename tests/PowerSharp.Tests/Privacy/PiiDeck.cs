// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.Privacy;

/// <summary>A deck with an invented address in every place that can hold text. The name before the <c>@</c> says which place it is, so that a test names what was missed.</summary>
internal static partial class PiiDeck
{
    public const string Domain = "@pii.example.com";

    /// <summary>The places that the seeded file must show, or the seed is wrong.</summary>
    public static IReadOnlyList<string> Places { get; } =
    [
        "alttext", "alttitle", "author", "cell", "chartcategory", "charttitle", "comment", "commentrich", "company", "creator", "customname", "customvalue", "customxml", "customxmlattribute", "cdata", "diagram", "diagramdrawing",
        "field", "keptlink", "layout", "linkedtarget", "master", "math", "nestedfile", "nestedlink", "notes", "rawattribute", "rawpart", "reply", "section", "seriesname", "shapename", "show", "split", "tagname", "tagvalue", "title", "tooltip", "unknownextension",
    ];

    public static string At(string place)
    {
        return place + Domain;
    }

    public static byte[] Build()
    {
        byte[] start = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>dia</a:t></a:r><a:r><a:t>gram@pii.example.com</a:t></a:r></a:p></dgm:t></dgm:pt>"
                + SmartArtDeck.Transitions + "</dgm:ptLst><dgm:cxnLst>" + SmartArtDeck.Connection + "</dgm:cxnLst>" + SmartArtDeck.Link,
            Shapes = "<dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/><dsp:txBody><a:bodyPr/><a:p><a:r><a:t>diagramdrawing@pii.example.com</a:t></a:r></a:p></dsp:txBody></dsp:sp>",
        }.Build();
        using Presentation deck = ObjectDecks.Load(start);
        Fill(deck);
        byte[] saved = ObjectDecks.Save(deck);

        // What only a file can hold: an extension that no model knows, a part behind an unknown relationship, and a thumbnail.
        byte[] edited = ObjectDecks.Edit(
            saved,
            static xml => xml.Replace("</p:sld>", "<p:extLst><p:ext uri=\"{0F0F0F0F-1111-2222-3333-444444444444}\"><x:data xmlns:x=\"urn:test:unknown\" owner=\"rawattribute&#64;pii.example.com\">unknownextension@pii.example.com<x:link xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:id=\"rId82\"/></x:data></p:ext></p:extLst></p:sld>", StringComparison.Ordinal),
            ObjectDecks.Relationship("rId81", "urn:test:relationship", "../custom/item1.xml")
                + ObjectDecks.Relationship("rId82", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "mailto:keptlink@pii.example.com", isExternal: true),
            ("ppt/custom/item1.xml", "application/x-test+xml", Encoding.UTF8.GetBytes("<x:i xmlns:x=\"urn:x\" n=\"4111111111111111\"><x:e>rawpart@pii.example.com</x:e></x:i>")),
            ("docProps/thumbnail.jpeg", "image/jpeg", ObjectDecks.Png));
        return EditEntry(edited, "_rels/.rels", static xml => xml.Contains("thumbnail", StringComparison.Ordinal)
            ? xml
            : xml.Replace("</Relationships>", "<Relationship Id=\"rIdT\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail\" Target=\"docProps/thumbnail.jpeg\"/></Relationships>", StringComparison.Ordinal));
    }

    public static byte[] EditEntry(byte[] package, string name, Func<string, string> edit)
    {
        var buffer = new MemoryStream();
        buffer.Write(package);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            string text;
            using (var reader = new StreamReader(zip.GetEntry(name)!.Open()))
            {
                text = reader.ReadToEnd();
            }

            zip.GetEntry(name)!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(edit(text));
        }

        return buffer.ToArray();
    }

    /// <summary>Finds the places whose address is anywhere in a package: in each entry, in packages inside it, over split runs, behind entities and percent signs, and in the names of the entries. It shares no code with the library.</summary>
    public static SortedSet<string> Search(byte[] package)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            if (bytes.AsSpan().StartsWith("PK"u8))
            {
                found.UnionWith(Search(bytes));
                continue;
            }

            string text = Encoding.UTF8.GetString(bytes);
            string decoded = System.Net.WebUtility.HtmlDecode(text);
            foreach (string view in new[] { entry.FullName, text, decoded, Uri.UnescapeDataString(decoded), System.Net.WebUtility.HtmlDecode(Tag().Replace(text, string.Empty)), Encoding.Unicode.GetString(bytes) })
            {
                foreach (Match match in Address().Matches(view))
                {
                    string name = match.Groups[1].Value;
                    
                    // In the raw view an address that is split over runs shows its end only.
                    found.Add(Places.FirstOrDefault(place => name.EndsWith(place, StringComparison.Ordinal)) ?? Places.FirstOrDefault(place => place.EndsWith(name, StringComparison.Ordinal)) ?? name);
                }
            }
        }

        return found;
    }

    private static void Fill(Presentation deck)
    {
        Slide slide = deck.Slides[0];
        static Rect2D Box(double y)
        {
            return new Rect2D(Length.FromInches(1), Length.FromInches(y), Length.FromInches(3), Length.FromInches(1));
        }

        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(1), "Call sp");
        box.Name = At("shapename");
        box.AltText = At("alttext");
        box.AltTextTitle = At("alttitle");
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        ((Run)paragraph.Items[0]).Properties.Bold = true;
        paragraph.AppendRun("lit@pii.exam").Properties.Italic = true;
        paragraph.AppendRun("ple.com now").Properties.ClickHyperlink = Hyperlink.ToUrl("mailto:linkedtarget%40pii.example.com?subject=Hi") with { Tooltip = At("tooltip") };
        Paragraph second = box.TextBody.AddParagraph("Field ");
        second.AppendField(FieldType.Footer).CachedText = At("field");
        second.InsertMath(0, PowerSharp.Equations.MathItem.FromLatex(@"\text{math@pii.example.com}"));

        Table table = slide.Shapes.Shapes.AddTable(2, 2, Box(3));
        table.Rows[0].Cells[1].EnsureTextBody().SetText(At("cell"));
        ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(4), new NewChartData([new(At("seriesname"), [1, 4111111111111111])]) { Levels = [["plain", At("chartcategory")]] });
        frame.Chart.SetTitle(At("charttitle"));
        _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(Document(), "file.docx"), Box(5));

        slide.EnsureNotes().Text = At("notes");
        CommentAuthor author = deck.CommentAuthors.Add(At("author"), "A");
        Comment comment = slide.Comments.Add(author, "See " + At("comment"), new CommentOptions { Storage = CommentStorage.Modern });
        comment.RichBodyXml = comment.RichBodyXml;
        _ = comment.AddReply(author, At("reply"));
        Comment rich = slide.Comments.Add(author, At("commentrich"), new CommentOptions { Storage = CommentStorage.Modern });
        Assert.IsNotNull(rich);

        slide.CustomData.Tags.Add(At("tagname"), At("tagvalue"));
        deck.Layouts[0].Shapes.Shapes.AddTextBox(Box(1), At("layout"));
        deck.Masters[0].Shapes.Shapes.AddTextBox(Box(1), At("master"));
        _ = deck.Sections.Add(At("section"), slide);
        _ = deck.CustomShows.Add(At("show"), [slide]);
        deck.Properties.Core.Title = At("title");
        deck.Properties.Core.Creator = At("creator");
        deck.Properties.Extended.Company = At("company");
        _ = deck.Properties.Custom.Set(At("customname"), PropertyValue.From(At("customvalue")));
        _ = deck.CustomXmlParts.Add("<c owner=\"customxmlattribute@pii.example.com\">customxml@pii.example.com<![CDATA[ cdata@pii.example.com ]]></c>");
    }

    // A document of another program with a link and a package of its own inside.
    private static byte[] Document()
    {
        byte[] inner = Zip(("a.xml", "<p><t>nested</t><t>file@pii.example.com</t></p>"));
        using var output = new MemoryStream();
        output.Write(Zip(
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"),
            ("word/document.xml", "<w:document xmlns:w=\"urn:w\"><w:p><w:r><w:t>Plain</w:t></w:r></w:p></w:document>"),
            ("word/_rels/document.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"t\" Target=\"mailto:nestedlink@pii.example.com\" TargetMode=\"External\"/></Relationships>")));
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            using Stream entry = zip.CreateEntry("word/embeddings/inner.xlsx").Open();
            entry.Write(inner);
        }

        return output.ToArray();
    }

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in entries)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return output.ToArray();
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"([a-z]+)@pii\.example\.com")]
    private static partial Regex Address();
}
