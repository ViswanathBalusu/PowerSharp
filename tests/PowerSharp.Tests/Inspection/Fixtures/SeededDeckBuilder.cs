// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Privacy;

namespace PowerSharp.Tests.Inspection.Fixtures;

/// <summary>
/// Generated decks with hidden data of every category that has a detector (TR-ENH-005). Every seeded text holds <see cref="Secret"/>, so that a test sees at once
/// when a report shows what it found.
/// </summary>
internal static class SeededDeckBuilder
{
    public const string Secret = "Zanzibar";

    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string MsRel = "http://schemas.microsoft.com/office/";

    /// <summary>The seeded deck as a macro-enabled file.</summary>
    public static byte[] Build()
    {
        using Presentation deck = Create();
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptm);

        // What only a file holds: fonts, a label part, revision information, a thumbnail, an operation log and an image that nothing refers to.
        byte[] edited = ObjectDecks.Edit(
            output.ToArray(),
            static xml => xml,
            string.Empty,
            ("ppt/fonts/font1.fntdata", "application/x-fontdata", new byte[600]),
            ("ppt/revisionInfo.xml", "application/vnd.ms-powerpoint.revisioninfo+xml", Encoding.UTF8.GetBytes("<p1510:revInfo xmlns:p1510=\"http://schemas.microsoft.com/office/powerpoint/2015/10/main\"/>")),
            ("docMetadata/LabelInfo.xml", "application/vnd.ms-office.classificationlabels+xml", Encoding.UTF8.GetBytes("<clbl:labelList xmlns:clbl=\"http://schemas.microsoft.com/office/2020/mipLabelMetadata\"/>")),
            ("docProps/thumbnail.jpeg", "image/jpeg", ObjectDecks.Png),
            ("powersharp/oplog/log.jsonl", "application/x-ndjson", Encoding.UTF8.GetBytes("{\"actor\":\"" + Secret + "\"}\n")),
            ("ppt/media/image900.png", "image/png", ObjectDecks.Png));
        edited = PiiDeck.EditEntry(edited, "_rels/.rels", static xml => Append(
            xml,
            ObjectDecks.Relationship("rIdThumb", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", "docProps/thumbnail.jpeg")
                + ObjectDecks.Relationship("rIdLabel", MsRel + "2020/02/relationships/classificationlabels", "docMetadata/LabelInfo.xml")
                + ObjectDecks.Relationship("rIdLog", "http://schemas.powersharp.dev/2026/relationships/oplog", "powersharp/oplog/log.jsonl")));
        edited = PiiDeck.EditEntry(edited, "ppt/_rels/presentation.xml.rels", static xml => Append(
            xml,
            ObjectDecks.Relationship("rIdFont", Odr + "font", "fonts/font1.fntdata") + ObjectDecks.Relationship("rIdRev", MsRel + "2015/10/relationships/revisionInfo", "revisionInfo.xml")));
        return PiiDeck.EditEntry(edited, "ppt/presentation.xml", static xml => xml.Insert(
            xml.IndexOf("<p:defaultTextStyle", StringComparison.Ordinal),
            "<p:embeddedFontLst><p:embeddedFont><p:font typeface=\"" + Secret + "\"/><p:regular r:id=\"rIdFont\"/></p:embeddedFont></p:embeddedFontLst>"));
    }

    /// <summary>The seeded deck before it is saved: what the model alone can hold.</summary>
    public static Presentation Create()
    {
        // The sizes of the parts are in the report, and the length of a creation ID depends on its value.
        var deck = Presentation.Create(new CreateOptions { IdSeed = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11) });
        SlideLayout layout = deck.Layouts[^1];
        Slide first = deck.Slides.Add(layout);
        Slide second = deck.Slides.Add(layout);
        second.Hidden = true;

        AutoShape link = first.Shapes.Shapes.AddTextBox(Box(20, 20, 200, 40), "See the plan");
        ((Run)link.TextBody!.Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/" + Secret);
        AutoShape hidden = first.Shapes.Shapes.AddTextBox(Box(20, 80, 200, 40), Secret);
        hidden.IsHidden = true;
        _ = first.Shapes.Shapes.AddTextBox(Box(-400, 20, 200, 40), Secret);
        AutoShape tiny = first.Shapes.Shapes.AddTextBox(Box(20, 140, 200, 40), Secret);
        ((Run)tiny.TextBody!.Paragraphs[0].Items[0]).Properties.Size = Length.FromPoints(1);
        _ = first.Shapes.Shapes.AddTextBox(Box(320, 220, 100, 40), Secret);
        AutoShape cover = first.Shapes.Shapes.AddTextBox(Box(300, 200, 200, 100), "Cover");
        cover.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 128));
        _ = first.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(Encoding.ASCII.GetBytes(Secret), "file.txt"), Box(20, 320, 100, 60));
        _ = first.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(140, 320, 200, 150), new NewChartData([new(Secret, [1, 2])]) { Levels = [["a", "b"]] });

        first.EnsureNotes().Text = "Remember " + Secret;
        CommentAuthor author = deck.CommentAuthors.Add(Secret, "Z");
        _ = first.Comments.Add(author, "About " + Secret);
        first.GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(4);

        deck.Properties.Core.Creator = Secret;
        deck.Properties.Core.LastModifiedBy = Secret;
        deck.Properties.Extended.Company = Secret;
        _ = deck.Properties.Custom.Set("Project", PropertyValue.From(Secret));
        _ = deck.Properties.Custom.Set("MSIP_Label_aaaa1111_Name", PropertyValue.From(Secret));
        _ = deck.CustomXmlParts.Add("<plan>" + Secret + "</plan>");
        first.CustomData.Tags.Add("OWNER", Secret);
        _ = deck.Masters.AddClone(deck.Masters[0]);
        deck.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = "Sub Go()\r\n    ' " + Secret + "\r\nEnd Sub\r\n";
        return deck;
    }

    private static string Append(string relationships, string more)
    {
        return relationships.Replace("</Relationships>", more + "</Relationships>", StringComparison.Ordinal);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
